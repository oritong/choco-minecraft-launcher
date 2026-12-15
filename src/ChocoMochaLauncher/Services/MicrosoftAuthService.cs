using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ChocoMochaLauncher.Services;

public static class MicrosoftOAuthConfig
{
    public const string ApplicationName = "Choco Mocha Launcher";

    /// <summary>
    /// Azure App Registration Application (client) ID used as the public OAuth 2.0 <c>client_id</c>.
    /// </summary>
    public const string ApplicationClientId = "b54ceced-a716-4a8e-8005-e8a3e862de0f";

    public const string AuthorityTenant = "consumers";
    public const string Scope = "XboxLive.signin offline_access";

    public const string DeviceCodeEndpoint = $"https://login.microsoftonline.com/{AuthorityTenant}/oauth2/v2.0/devicecode";
    public const string TokenEndpoint = $"https://login.microsoftonline.com/{AuthorityTenant}/oauth2/v2.0/token";
    public const string XboxLiveAuthenticateEndpoint = "https://user.auth.xboxlive.com/user/authenticate";
    public const string XstsAuthorizeEndpoint = "https://xsts.auth.xboxlive.com/xsts/authorize";
    public const string MinecraftLoginWithXboxEndpoint = "https://api.minecraftservices.com/authentication/login_with_xbox";
    public const string MinecraftEntitlementsEndpoint = "https://api.minecraftservices.com/entitlements/mcstore";
    public const string MinecraftProfileEndpoint = "https://api.minecraftservices.com/minecraft/profile";
    public const string DefaultVerificationUri = "https://www.microsoft.com/link";
}

public sealed record MicrosoftDeviceCodePrompt(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    string? VerificationUriComplete,
    int ExpiresInSeconds,
    int IntervalSeconds,
    string Message);

public sealed record MicrosoftTokenResult(
    string AccessToken,
    string? RefreshToken,
    int ExpiresInSeconds);

public sealed record XboxLiveAuthResult(
    string Token,
    string UserHash);

public sealed record XstsAuthResult(
    string Token,
    string UserHash);

public sealed record MicrosoftMinecraftProfile(
    string Id,
    string Username)
{
    public Guid ParsedUuid => Guid.TryParse(Id, out var parsed)
        ? parsed
        : throw new FormatException($"Minecraft 档案 UUID 格式无效：{Id}");
}

public sealed record AuthStageTrace(
    string StageKey,
    string Title,
    bool Succeeded,
    int? HttpStatusCode,
    long ElapsedMs,
    string Detail);

public enum MicrosoftAuthOutcome
{
    Authenticated,
    LoginWithXboxForbidden,
    Failed,
    Cancelled
}

public sealed record MicrosoftAuthChainResult(
    MicrosoftAuthOutcome Outcome,
    IReadOnlyList<AuthStageTrace> Stages,
    MicrosoftTokenResult? MicrosoftTokens = null,
    XboxLiveAuthResult? XboxLive = null,
    XstsAuthResult? Xsts = null,
    string? MinecraftAccessToken = null,
    DateTimeOffset? MinecraftTokenExpiresAt = null,
    MicrosoftMinecraftProfile? Profile = null,
    bool? HasMinecraftEntitlement = null,
    int? LoginWithXboxStatusCode = null,
    string Summary = "",
    string? ErrorDetail = null)
{
    public bool IsOAuthToXstsVerified =>
        Stages.Any(s => s.StageKey == "microsoft_oauth" && s.Succeeded)
        && Stages.Any(s => s.StageKey == "xbox_live" && s.Succeeded)
        && Stages.Any(s => s.StageKey == "xsts" && s.Succeeded);
}

public sealed class MicrosoftAuthException : Exception
{
    public MicrosoftAuthException(string stageKey, string message, int? httpStatusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StageKey = stageKey;
        HttpStatusCode = httpStatusCode;
    }

    public string StageKey { get; }
    public int? HttpStatusCode { get; }
}

/// <summary>
/// Implements Microsoft OAuth 2.0 Device Code -> Xbox Live -> XSTS -> Minecraft Services authentication.
/// </summary>
public sealed class MicrosoftAuthService : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    public MicrosoftAuthService(
        HttpMessageHandler? handler = null,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _http = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(30) }
            : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"{MicrosoftOAuthConfig.ApplicationName.Replace(" ", "", StringComparison.Ordinal)}/0.1.0");
        _ownsHttp = true;
        _delayAsync = delayAsync ?? Task.Delay;
    }

    public string ClientId => MicrosoftOAuthConfig.ApplicationClientId;

    public async Task<MicrosoftDeviceCodePrompt> RequestDeviceCodeAsync(CancellationToken cancellationToken = default)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = MicrosoftOAuthConfig.ApplicationClientId,
            ["scope"] = MicrosoftOAuthConfig.Scope
        };

        var (status, body) = await PostFormAsync(MicrosoftOAuthConfig.DeviceCodeEndpoint, form, cancellationToken);
        using var doc = ParseJsonOrThrow("microsoft_oauth", status, body, "无法请求 Microsoft 设备代码");
        var root = doc.RootElement;

        if (status < 200 || status >= 300)
        {
            var err = ReadString(root, "error") ?? $"HTTP {status}";
            var desc = ReadString(root, "error_description");
            throw new MicrosoftAuthException("microsoft_oauth", FormatOAuthError("请求设备代码失败", err, desc), status);
        }

        var deviceCode = RequireString(root, "device_code", "microsoft_oauth", status);
        var userCode = RequireString(root, "user_code", "microsoft_oauth", status);
        var verificationUri = ReadString(root, "verification_uri") ?? MicrosoftOAuthConfig.DefaultVerificationUri;
        var verificationUriComplete = ReadString(root, "verification_uri_complete");
        var expiresIn = ReadInt(root, "expires_in") ?? 900;
        var interval = Math.Max(1, ReadInt(root, "interval") ?? 5);
        var message = ReadString(root, "message") ?? $"请访问 {verificationUri} 并输入代码 {userCode}。";

        return new MicrosoftDeviceCodePrompt(deviceCode, userCode, verificationUri, verificationUriComplete, expiresIn, interval, message);
    }

    public async Task<MicrosoftTokenResult> PollDeviceCodeTokenAsync(
        MicrosoftDeviceCodePrompt prompt,
        IProgress<string>? statusProgress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var intervalSeconds = Math.Max(1, prompt.IntervalSeconds);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(10, prompt.ExpiresInSeconds));

        while (DateTimeOffset.UtcNow < deadline)
        {
            await _delayAsync(TimeSpan.FromSeconds(intervalSeconds), cancellationToken);

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["client_id"] = MicrosoftOAuthConfig.ApplicationClientId,
                ["device_code"] = prompt.DeviceCode
            };

            var (status, body) = await PostFormAsync(MicrosoftOAuthConfig.TokenEndpoint, form, cancellationToken);
            using var doc = ParseJsonOrThrow("microsoft_oauth", status, body, "轮询 Microsoft OAuth 令牌失败");
            var root = doc.RootElement;

            if (status >= 200 && status < 300)
            {
                var accessToken = RequireString(root, "access_token", "microsoft_oauth", status);
                var refreshToken = ReadString(root, "refresh_token");
                var expiresIn = ReadInt(root, "expires_in") ?? 3600;
                return new MicrosoftTokenResult(accessToken, refreshToken, expiresIn);
            }

            var error = ReadString(root, "error") ?? string.Empty;
            if (string.Equals(error, "authorization_pending", StringComparison.OrdinalIgnoreCase))
            {
                statusProgress?.Report($"正在等待浏览器完成 Microsoft 授权（代码：{prompt.UserCode}）…");
                continue;
            }

            if (string.Equals(error, "slow_down", StringComparison.OrdinalIgnoreCase))
            {
                intervalSeconds += 5;
                statusProgress?.Report($"授权服务器要求放慢轮询频率（间隔 {intervalSeconds}s）…");
                continue;
            }

            if (string.Equals(error, "authorization_declined", StringComparison.OrdinalIgnoreCase))
                throw new MicrosoftAuthException("microsoft_oauth", "用户拒绝或取消了 Microsoft 登录授权。", status);

            if (string.Equals(error, "expired_token", StringComparison.OrdinalIgnoreCase))
                throw new MicrosoftAuthException("microsoft_oauth", "设备登录代码已过期，请重新获取并完成验证。", status);

            var desc = ReadString(root, "error_description");
            throw new MicrosoftAuthException("microsoft_oauth", FormatOAuthError("获取 Microsoft OAuth 令牌失败", error, desc), status);
        }

        throw new MicrosoftAuthException("microsoft_oauth", "等待 Microsoft 浏览器登录超时，请重新开始。");
    }

    public async Task<MicrosoftTokenResult> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new MicrosoftAuthException("microsoft_oauth", "缺少 Microsoft Refresh Token，请重新登录。");

        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = MicrosoftOAuthConfig.ApplicationClientId,
            ["refresh_token"] = refreshToken.Trim(),
            ["scope"] = MicrosoftOAuthConfig.Scope
        };

        var (status, body) = await PostFormAsync(MicrosoftOAuthConfig.TokenEndpoint, form, cancellationToken);
        using var doc = ParseJsonOrThrow("microsoft_oauth", status, body, "刷新 Microsoft OAuth 令牌失败");
        var root = doc.RootElement;

        if (status < 200 || status >= 300)
        {
            var err = ReadString(root, "error") ?? $"HTTP {status}";
            var desc = ReadString(root, "error_description");
            throw new MicrosoftAuthException("microsoft_oauth", FormatOAuthError("刷新 Microsoft 令牌失败", err, desc), status);
        }

        var accessToken = RequireString(root, "access_token", "microsoft_oauth", status);
        var rotatedRefreshToken = ReadString(root, "refresh_token") ?? refreshToken.Trim();
        var expiresIn = ReadInt(root, "expires_in") ?? 3600;
        return new MicrosoftTokenResult(accessToken, rotatedRefreshToken, expiresIn);
    }

    public async Task<XboxLiveAuthResult> AuthenticateXboxLiveAsync(string microsoftAccessToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(microsoftAccessToken))
            throw new MicrosoftAuthException("xbox_live", "Microsoft Access Token 不能为空。");

        var payload = JsonSerializer.Serialize(new
        {
            Properties = new
            {
                AuthMethod = "RPS",
                SiteName = "user.auth.xboxlive.com",
                RpsTicket = "d=" + microsoftAccessToken
            },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        });

        var (status, body) = await PostJsonAsync(MicrosoftOAuthConfig.XboxLiveAuthenticateEndpoint, payload, cancellationToken);
        if (status < 200 || status >= 300)
            throw new MicrosoftAuthException("xbox_live", $"Xbox Live 身份验证失败（HTTP {status}）。", status);

        using var doc = ParseJsonOrThrow("xbox_live", status, body, "解析 Xbox Live 响应失败");
        var root = doc.RootElement;
        var token = RequireString(root, "Token", "xbox_live", status);
        var uhs = ExtractUserHash(root)
            ?? throw new MicrosoftAuthException("xbox_live", "Xbox Live 响应中缺少 DisplayClaims.xui[0].uhs。", status);
        return new XboxLiveAuthResult(token, uhs);
    }

    public async Task<XstsAuthResult> AuthorizeXstsAsync(string xboxLiveToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(xboxLiveToken))
            throw new MicrosoftAuthException("xsts", "Xbox Live Token 不能为空。");

        var payload = JsonSerializer.Serialize(new
        {
            Properties = new
            {
                SandboxId = "RETAIL",
                UserTokens = new[] { xboxLiveToken }
            },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        });

        var (status, body) = await PostJsonAsync(MicrosoftOAuthConfig.XstsAuthorizeEndpoint, payload, cancellationToken);
        if (status < 200 || status >= 300)
        {
            var friendly = DescribeXstsFailure(status, body);
            throw new MicrosoftAuthException("xsts", friendly, status);
        }

        using var doc = ParseJsonOrThrow("xsts", status, body, "解析 XSTS 响应失败");
        var root = doc.RootElement;
        var token = RequireString(root, "Token", "xsts", status);
        var uhs = ExtractUserHash(root)
            ?? throw new MicrosoftAuthException("xsts", "XSTS 响应中缺少 DisplayClaims.xui[0].uhs。", status);
        return new XstsAuthResult(token, uhs);
    }

    public async Task<MicrosoftAuthChainResult> CompleteChainFromMicrosoftTokenAsync(
        MicrosoftTokenResult msTokens,
        IProgress<AuthStageTrace>? stageProgress = null,
        AuthStageTrace? existingOAuthTrace = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(msTokens);
        var stages = new List<AuthStageTrace>();
        if (existingOAuthTrace is not null)
        {
            stages.Add(existingOAuthTrace);
        }
        else
        {
            var oauthTrace = new AuthStageTrace("microsoft_oauth", "Microsoft OAuth 2.0", true, 200, 0, "已获取 Microsoft OAuth 令牌");
            stages.Add(oauthTrace);
            stageProgress?.Report(oauthTrace);
        }

        XboxLiveAuthResult xbl;
        var sw = Stopwatch.StartNew();
        try
        {
            xbl = await AuthenticateXboxLiveAsync(msTokens.AccessToken, cancellationToken);
            sw.Stop();
            var trace = new AuthStageTrace("xbox_live", "Xbox Live 身份验证", true, 200, sw.ElapsedMilliseconds,
                $"成功获取 XBL Token 与用户哈希（uhs：{MaskUserHash(xbl.UserHash)}）");
            stages.Add(trace);
            stageProgress?.Report(trace);
        }
        catch (OperationCanceledException)
        {
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Cancelled, stages, msTokens, Summary: "已取消登录测试。");
        }
        catch (Exception ex)
        {
            sw.Stop();
            var code = (ex as MicrosoftAuthException)?.HttpStatusCode;
            var trace = new AuthStageTrace("xbox_live", "Xbox Live 身份验证", false, code, sw.ElapsedMilliseconds, ex.Message);
            stages.Add(trace);
            stageProgress?.Report(trace);
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Failed, stages, msTokens, Summary: "Xbox Live 身份验证失败。", ErrorDetail: ex.Message);
        }

        XstsAuthResult xsts;
        sw.Restart();
        try
        {
            xsts = await AuthorizeXstsAsync(xbl.Token, cancellationToken);
            sw.Stop();
            var trace = new AuthStageTrace("xsts", "XSTS 授权", true, 200, sw.ElapsedMilliseconds,
                $"成功获取 Minecraft XSTS 令牌（uhs：{MaskUserHash(xsts.UserHash)}）");
            stages.Add(trace);
            stageProgress?.Report(trace);
        }
        catch (OperationCanceledException)
        {
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Cancelled, stages, msTokens, xbl, Summary: "已取消登录测试。");
        }
        catch (Exception ex)
        {
            sw.Stop();
            var code = (ex as MicrosoftAuthException)?.HttpStatusCode;
            var trace = new AuthStageTrace("xsts", "XSTS 授权", false, code, sw.ElapsedMilliseconds, ex.Message);
            stages.Add(trace);
            stageProgress?.Report(trace);
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Failed, stages, msTokens, xbl, Summary: "XSTS 授权失败。", ErrorDetail: ex.Message);
        }

        // Step 4: Minecraft Services login_with_xbox
        sw.Restart();
        int loginStatus;
        string loginBody;
        try
        {
            var identityPayload = JsonSerializer.Serialize(new
            {
                identityToken = $"XBL3.0 x={xsts.UserHash};{xsts.Token}"
            });
            (loginStatus, loginBody) = await PostJsonAsync(MicrosoftOAuthConfig.MinecraftLoginWithXboxEndpoint, identityPayload, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Cancelled, stages, msTokens, xbl, xsts, Summary: "已取消登录测试。");
        }
        catch (Exception ex)
        {
            sw.Stop();
            var trace = new AuthStageTrace("login_with_xbox", "Minecraft login_with_xbox", false, null, sw.ElapsedMilliseconds, ex.Message);
            stages.Add(trace);
            stageProgress?.Report(trace);
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Failed, stages, msTokens, xbl, xsts, Summary: "请求 Minecraft login_with_xbox 失败。", ErrorDetail: ex.Message);
        }

        sw.Stop();
        if (loginStatus == (int)HttpStatusCode.Forbidden)
        {
            var forbiddenTrace = new AuthStageTrace(
                "login_with_xbox",
                "Minecraft login_with_xbox",
                true,
                loginStatus,
                sw.ElapsedMilliseconds,
                "返回 HTTP 403 Forbidden：微软 OAuth → Xbox Live → XSTS 链路已全部打通，等待 Mojang 应用白名单审批。");
            stages.Add(forbiddenTrace);
            stageProgress?.Report(forbiddenTrace);
            return new MicrosoftAuthChainResult(
                MicrosoftAuthOutcome.LoginWithXboxForbidden,
                stages,
                msTokens,
                xbl,
                xsts,
                LoginWithXboxStatusCode: loginStatus,
                Summary: "测试通过：微软 OAuth → Xbox Live → XSTS 均已成功，login_with_xbox 返回 HTTP 403（符合 Mojang 审核前预期）。",
                ErrorDetail: SanitizeSnippet(loginBody));
        }

        if (loginStatus < 200 || loginStatus >= 300)
        {
            var errMsg = $"Minecraft login_with_xbox 返回 HTTP {loginStatus}。{SanitizeSnippet(loginBody)}".Trim();
            var failTrace = new AuthStageTrace("login_with_xbox", "Minecraft login_with_xbox", false, loginStatus, sw.ElapsedMilliseconds, errMsg);
            stages.Add(failTrace);
            stageProgress?.Report(failTrace);
            return new MicrosoftAuthChainResult(
                MicrosoftAuthOutcome.Failed,
                stages,
                msTokens,
                xbl,
                xsts,
                LoginWithXboxStatusCode: loginStatus,
                Summary: $"Minecraft login_with_xbox 失败（HTTP {loginStatus}）。",
                ErrorDetail: errMsg);
        }

        string mcAccessToken;
        DateTimeOffset mcExpiresAt;
        try
        {
            using var mcDoc = ParseJsonOrThrow("login_with_xbox", loginStatus, loginBody, "解析 Minecraft login_with_xbox 响应失败");
            mcAccessToken = RequireString(mcDoc.RootElement, "access_token", "login_with_xbox", loginStatus);
            var expiresIn = ReadInt(mcDoc.RootElement, "expires_in") ?? 86400;
            mcExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn));
            var okTrace = new AuthStageTrace("login_with_xbox", "Minecraft login_with_xbox", true, loginStatus, sw.ElapsedMilliseconds,
                "成功获取 Minecraft 访问令牌");
            stages.Add(okTrace);
            stageProgress?.Report(okTrace);
        }
        catch (Exception ex)
        {
            var parseFail = new AuthStageTrace("login_with_xbox", "Minecraft login_with_xbox", false, loginStatus, sw.ElapsedMilliseconds, ex.Message);
            stages.Add(parseFail);
            stageProgress?.Report(parseFail);
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Failed, stages, msTokens, xbl, xsts, LoginWithXboxStatusCode: loginStatus,
                Summary: "解析 Minecraft 访问令牌失败。", ErrorDetail: ex.Message);
        }

        bool? hasEntitlement = await CheckEntitlementsAsync(mcAccessToken, cancellationToken);

        sw.Restart();
        try
        {
            var profile = await GetMinecraftProfileAsync(mcAccessToken, cancellationToken);
            sw.Stop();
            var profileTrace = new AuthStageTrace("minecraft_profile", "Minecraft 档案查询", true, 200, sw.ElapsedMilliseconds,
                $"已获取玩家档案：{profile.Username}（{profile.ParsedUuid:D}）");
            stages.Add(profileTrace);
            stageProgress?.Report(profileTrace);
            return new MicrosoftAuthChainResult(
                MicrosoftAuthOutcome.Authenticated,
                stages,
                msTokens,
                xbl,
                xsts,
                mcAccessToken,
                mcExpiresAt,
                profile,
                hasEntitlement,
                loginStatus,
                Summary: $"已登录 Microsoft 正版账户「{profile.Username}」。");
        }
        catch (OperationCanceledException)
        {
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Cancelled, stages, msTokens, xbl, xsts, LoginWithXboxStatusCode: loginStatus, Summary: "已取消登录。");
        }
        catch (Exception ex)
        {
            sw.Stop();
            var code = (ex as MicrosoftAuthException)?.HttpStatusCode;
            var failProfile = new AuthStageTrace("minecraft_profile", "Minecraft 档案查询", false, code, sw.ElapsedMilliseconds, ex.Message);
            stages.Add(failProfile);
            stageProgress?.Report(failProfile);
            return new MicrosoftAuthChainResult(
                MicrosoftAuthOutcome.Failed,
                stages,
                msTokens,
                xbl,
                xsts,
                HasMinecraftEntitlement: hasEntitlement,
                LoginWithXboxStatusCode: loginStatus,
                Summary: "获取 Minecraft 档案失败。",
                ErrorDetail: ex.Message);
        }
    }

    public async Task<MicrosoftAuthChainResult> RefreshAndAuthenticateMinecraftAsync(
        string refreshToken,
        IProgress<AuthStageTrace>? stageProgress = null,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        MicrosoftTokenResult msTokens;
        try
        {
            msTokens = await RefreshTokenAsync(refreshToken, cancellationToken);
            sw.Stop();
            var trace = new AuthStageTrace("microsoft_oauth", "Microsoft OAuth 刷新", true, 200, sw.ElapsedMilliseconds, "成功刷新 Microsoft OAuth 令牌");
            stageProgress?.Report(trace);
            return await CompleteChainFromMicrosoftTokenAsync(msTokens, stageProgress, trace, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Cancelled, [], Summary: "已取消刷新。");
        }
        catch (Exception ex)
        {
            sw.Stop();
            var code = (ex as MicrosoftAuthException)?.HttpStatusCode;
            var trace = new AuthStageTrace("microsoft_oauth", "Microsoft OAuth 刷新", false, code, sw.ElapsedMilliseconds, ex.Message);
            stageProgress?.Report(trace);
            return new MicrosoftAuthChainResult(MicrosoftAuthOutcome.Failed, [trace], Summary: "刷新 Microsoft 登录凭据失败。", ErrorDetail: ex.Message);
        }
    }

    public async Task<MicrosoftMinecraftProfile> GetMinecraftProfileAsync(string minecraftAccessToken, CancellationToken cancellationToken = default)
    {
        var (status, body) = await GetAuthorizedAsync(MicrosoftOAuthConfig.MinecraftProfileEndpoint, minecraftAccessToken, cancellationToken);
        if (status == (int)HttpStatusCode.NotFound)
            throw new MicrosoftAuthException("minecraft_profile", "该 Microsoft 账户尚未购买 Minecraft Java 版，或尚未设置游戏角色名（HTTP 404）。", status);
        if (status < 200 || status >= 300)
            throw new MicrosoftAuthException("minecraft_profile", $"查询 Minecraft 档案失败（HTTP {status}）。", status);

        using var doc = ParseJsonOrThrow("minecraft_profile", status, body, "解析 Minecraft 档案失败");
        var id = RequireString(doc.RootElement, "id", "minecraft_profile", status);
        var name = RequireString(doc.RootElement, "name", "minecraft_profile", status);
        var profile = new MicrosoftMinecraftProfile(id, name);
        _ = profile.ParsedUuid;
        return profile;
    }

    private async Task<bool?> CheckEntitlementsAsync(string minecraftAccessToken, CancellationToken cancellationToken)
    {
        try
        {
            var (status, body) = await GetAuthorizedAsync(MicrosoftOAuthConfig.MinecraftEntitlementsEndpoint, minecraftAccessToken, cancellationToken);
            if (status < 200 || status >= 300) return null;
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return false;
            return items.GetArrayLength() > 0;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }

    private async Task<(int StatusCode, string Body)> PostFormAsync(string url, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await _http.PostAsync(url, content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }

    private async Task<(int StatusCode, string Body)> PostJsonAsync(string url, string jsonBody, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(jsonBody));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Content = content;
        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }

    private async Task<(int StatusCode, string Body)> GetAuthorizedAsync(string url, string bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }

    private static JsonDocument ParseJsonOrThrow(string stageKey, int status, string body, string contextMessage)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(body))
                throw new MicrosoftAuthException(stageKey, $"{contextMessage}（HTTP {status}，响应体为空）。", status);
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new MicrosoftAuthException(stageKey, $"{contextMessage}（HTTP {status}，非 JSON 响应）。", status, ex);
        }
    }

    private static string? ExtractUserHash(JsonElement root)
    {
        if (!root.TryGetProperty("DisplayClaims", out var claims) || claims.ValueKind != JsonValueKind.Object) return null;
        if (!claims.TryGetProperty("xui", out var xui) || xui.ValueKind != JsonValueKind.Array) return null;
        foreach (var entry in xui.EnumerateArray())
        {
            var uhs = ReadString(entry, "uhs");
            if (!string.IsNullOrWhiteSpace(uhs)) return uhs;
        }
        return null;
    }

    private static string DescribeXstsFailure(int status, string body)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                long? xErr = null;
                if (root.TryGetProperty("XErr", out var xErrNode))
                {
                    if (xErrNode.ValueKind == JsonValueKind.Number && xErrNode.TryGetInt64(out var n)) xErr = n;
                    else if (xErrNode.ValueKind == JsonValueKind.String && long.TryParse(xErrNode.GetString(), out var parsed)) xErr = parsed;
                }

                var msg = ReadString(root, "Message");
                var mapped = xErr switch
                {
                    2148916233 => "该 Microsoft 账户尚未创建 Xbox 资料，请先登录 xbox.com 创建玩家代号后重试。",
                    2148916235 => "当前账户所在国家或地区暂不支持 Xbox Live 服务。",
                    2148916236 or 2148916237 => "该账户需要进行成人身份验证，请前往 xbox.com 完成验证后重试。",
                    2148916238 => "该账户属于未成年人账户，需要由家庭组管理员在微软家庭安全中添加并授权。",
                    _ => null
                };
                if (mapped is not null) return $"{mapped}（XErr {xErr}）";
                if (xErr is not null) return $"XSTS 授权失败（HTTP {status}，XErr {xErr}）：{msg ?? "未知错误"}";
            }
            catch (JsonException) { }
        }
        return $"XSTS 授权失败（HTTP {status}）。";
    }

    private static string FormatOAuthError(string prefix, string error, string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return $"{prefix}：{error}";
        var firstLine = description.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? description;
        if (firstLine.Length > 220) firstLine = firstLine[..220] + "…";
        return $"{prefix}（{error}）：{firstLine}";
    }

    private static string SanitizeSnippet(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        var flat = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return flat.Length > 180 ? flat[..180] + "…" : flat;
    }

    private static string MaskUserHash(string uhs)
    {
        if (string.IsNullOrWhiteSpace(uhs)) return "***";
        return uhs.Length <= 4 ? "***" : uhs[..4] + "***";
    }

    private static string RequireString(JsonElement root, string name, string stageKey, int status) =>
        ReadString(root, name)
        ?? throw new MicrosoftAuthException(stageKey, $"响应缺少必要字段「{name}」（HTTP {status}）。", status);

    private static string? ReadString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static int? ReadInt(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var prop) && prop.TryGetInt32(out var val)
            ? val
            : null;

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
