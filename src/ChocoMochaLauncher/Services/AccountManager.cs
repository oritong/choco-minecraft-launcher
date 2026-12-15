using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>
/// Manages local offline accounts (HMCL MD5 v3 UUID) and Microsoft OAuth accounts with DPAPI-protected tokens.
/// Backed by the additive <c>accounts</c> section in <see cref="SettingsStore"/>.
/// </summary>
public sealed partial class AccountManager
{
    private readonly SettingsStore _settings;
    private readonly MicrosoftAuthService _microsoftAuth;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AccountManager(SettingsStore settings, MicrosoftAuthService? microsoftAuth = null)
    {
        _settings = settings;
        _microsoftAuth = microsoftAuth ?? new MicrosoftAuthService();
    }

    public MicrosoftAuthService MicrosoftAuth => _microsoftAuth;

    public event Action? Changed;

    public IReadOnlyList<LauncherAccount> Accounts => _settings.Accounts.Accounts.ToArray();

    public LauncherAccount? ActiveAccount
    {
        get
        {
            var data = _settings.Accounts;
            if (data.Accounts.Count == 0) return null;
            if (!string.IsNullOrWhiteSpace(data.SelectedAccountId))
            {
                var found = data.Accounts.FirstOrDefault(item => string.Equals(item.Id, data.SelectedAccountId, StringComparison.OrdinalIgnoreCase));
                if (found is not null) return found;
            }
            return data.Accounts[0];
        }
    }

    public static string? ValidateOfflineUsername(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "请输入玩家名称。";
        if (trimmed.Length > 32) return "玩家名称不能超过 32 个字符。";
        if (trimmed.Any(char.IsControl) || trimmed.Any(char.IsWhiteSpace))
            return "玩家名称不能包含空格或控制字符。";
        return null;
    }

    public static bool IsStandardMojangUsername(string username) =>
        MojangNameRegex().IsMatch(username);

    public async Task<LauncherAccount> AddOfflineAccountAsync(string username, string? customUuidText = null, bool setActive = true, CancellationToken cancellationToken = default)
    {
        var error = ValidateOfflineUsername(username);
        if (error is not null) throw new ArgumentException(error, nameof(username));
        var trimmed = username.Trim();

        Guid uuid;
        if (string.IsNullOrWhiteSpace(customUuidText))
        {
            uuid = HmclAuthInfo.ComputeOfflineUuid(trimmed);
        }
        else if (!Guid.TryParse(customUuidText.Trim(), out uuid))
        {
            throw new ArgumentException("自定义 UUID 格式无效（示例：00000000-0000-3000-8000-000000000000 或 32 位十六进制）。", nameof(customUuidText));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = Clone(_settings.Accounts);
            var existing = current.Accounts.FirstOrDefault(item =>
                item.Kind == AccountKind.Offline && string.Equals(item.Username, trimmed, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Uuid = uuid.ToString("D");
                if (setActive) current.SelectedAccountId = existing.Id;
                await _settings.SaveAccountsAsync(current, cancellationToken);
                Changed?.Invoke();
                return existing;
            }

            var created = new LauncherAccount
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = AccountKind.Offline,
                Username = trimmed,
                Uuid = uuid.ToString("D"),
                CreatedAt = DateTimeOffset.UtcNow
            };
            current.Accounts.Add(created);
            if (setActive || string.IsNullOrWhiteSpace(current.SelectedAccountId))
                current.SelectedAccountId = created.Id;
            await _settings.SaveAccountsAsync(current, cancellationToken);
            Changed?.Invoke();
            return created;
        }
        finally { _gate.Release(); }
    }

    public async Task<LauncherAccount> AddOrUpdateMicrosoftAccountAsync(
        MicrosoftMinecraftProfile profile,
        MicrosoftTokenResult msTokens,
        string minecraftAccessToken,
        DateTimeOffset minecraftTokenExpiresAt,
        bool setActive = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(msTokens);
        if (string.IsNullOrWhiteSpace(minecraftAccessToken))
            throw new ArgumentException("Minecraft 访问令牌不能为空。", nameof(minecraftAccessToken));

        var parsedUuid = profile.ParsedUuid;
        var protectedRefresh = DpapiSecretProtector.Protect(msTokens.RefreshToken);
        var protectedMcToken = DpapiSecretProtector.Protect(minecraftAccessToken);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = Clone(_settings.Accounts);
            var existing = current.Accounts.FirstOrDefault(item =>
                item.Kind == AccountKind.Microsoft && item.ParsedUuid == parsedUuid);
            if (existing is not null)
            {
                existing.Username = profile.Username;
                existing.Uuid = parsedUuid.ToString("D");
                if (!string.IsNullOrWhiteSpace(protectedRefresh))
                    existing.ProtectedMicrosoftRefreshToken = protectedRefresh;
                existing.ProtectedMinecraftAccessToken = protectedMcToken;
                existing.MinecraftTokenExpiresAt = minecraftTokenExpiresAt;
                existing.LastRefreshedAt = DateTimeOffset.UtcNow;
                if (setActive) current.SelectedAccountId = existing.Id;
                await _settings.SaveAccountsAsync(current, cancellationToken);
                Changed?.Invoke();
                return existing;
            }

            var created = new LauncherAccount
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = AccountKind.Microsoft,
                Username = profile.Username,
                Uuid = parsedUuid.ToString("D"),
                CreatedAt = DateTimeOffset.UtcNow,
                ProtectedMicrosoftRefreshToken = protectedRefresh,
                ProtectedMinecraftAccessToken = protectedMcToken,
                MinecraftTokenExpiresAt = minecraftTokenExpiresAt,
                LastRefreshedAt = DateTimeOffset.UtcNow
            };
            current.Accounts.Add(created);
            if (setActive || string.IsNullOrWhiteSpace(current.SelectedAccountId))
                current.SelectedAccountId = created.Id;
            await _settings.SaveAccountsAsync(current, cancellationToken);
            Changed?.Invoke();
            return created;
        }
        finally { _gate.Release(); }
    }

    public async Task SelectAccountAsync(string? accountId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = Clone(_settings.Accounts);
            if (string.IsNullOrWhiteSpace(accountId))
            {
                current.SelectedAccountId = null;
            }
            else if (current.Accounts.Any(item => string.Equals(item.Id, accountId, StringComparison.OrdinalIgnoreCase)))
            {
                current.SelectedAccountId = accountId;
            }
            await _settings.SaveAccountsAsync(current, cancellationToken);
            Changed?.Invoke();
        }
        finally { _gate.Release(); }
    }

    public async Task RemoveAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = Clone(_settings.Accounts);
            current.Accounts.RemoveAll(item => string.Equals(item.Id, accountId, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(current.SelectedAccountId, accountId, StringComparison.OrdinalIgnoreCase))
                current.SelectedAccountId = current.Accounts.FirstOrDefault()?.Id;
            await _settings.SaveAccountsAsync(current, cancellationToken);
            Changed?.Invoke();
        }
        finally { _gate.Release(); }
    }

    public HmclAuthInfo CreateAuthInfo(LauncherAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.Kind == AccountKind.Microsoft)
        {
            var token = DpapiSecretProtector.Unprotect(account.ProtectedMinecraftAccessToken);
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException($"Microsoft 账户「{account.Username}」的访问令牌不可用，请在「账户」页刷新或重新登录。");
            return HmclAuthInfo.CreateMicrosoft(account.Username, account.ParsedUuid, token);
        }
        return HmclAuthInfo.CreateOffline(account.Username, account.ParsedUuid);
    }

    public async Task<HmclAuthInfo> ResolveAuthInfoAsync(LauncherAccount account, bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.Kind != AccountKind.Microsoft)
            return HmclAuthInfo.CreateOffline(account.Username, account.ParsedUuid);

        var cachedToken = DpapiSecretProtector.Unprotect(account.ProtectedMinecraftAccessToken);
        if (!forceRefresh
            && !string.IsNullOrWhiteSpace(cachedToken)
            && account.MinecraftTokenExpiresAt is { } expiresAt
            && expiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            return HmclAuthInfo.CreateMicrosoft(account.Username, account.ParsedUuid, cachedToken);
        }

        var refreshToken = DpapiSecretProtector.Unprotect(account.ProtectedMicrosoftRefreshToken);
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new InvalidOperationException($"Microsoft 账户「{account.Username}」缺少刷新凭据，请前往「账户」页重新登录。");

        var chain = await _microsoftAuth.RefreshAndAuthenticateMinecraftAsync(refreshToken, cancellationToken: cancellationToken);
        if (chain.Outcome != MicrosoftAuthOutcome.Authenticated
            || chain.Profile is null
            || chain.MicrosoftTokens is null
            || string.IsNullOrWhiteSpace(chain.MinecraftAccessToken))
        {
            throw new InvalidOperationException(chain.ErrorDetail ?? chain.Summary);
        }

        var isActive = string.Equals(_settings.Accounts.SelectedAccountId, account.Id, StringComparison.OrdinalIgnoreCase);
        var updated = await AddOrUpdateMicrosoftAccountAsync(
            chain.Profile,
            chain.MicrosoftTokens,
            chain.MinecraftAccessToken,
            chain.MinecraftTokenExpiresAt ?? DateTimeOffset.UtcNow.AddHours(20),
            setActive: isActive,
            cancellationToken: cancellationToken);
        return HmclAuthInfo.CreateMicrosoft(updated.Username, updated.ParsedUuid, chain.MinecraftAccessToken);
    }

    private static AccountSettings Clone(AccountSettings source) => new()
    {
        SelectedAccountId = source.SelectedAccountId,
        Accounts = source.Accounts.Select(item => new LauncherAccount
        {
            Id = item.Id,
            Kind = item.Kind,
            Username = item.Username,
            Uuid = item.Uuid,
            CreatedAt = item.CreatedAt,
            ProtectedMicrosoftRefreshToken = item.ProtectedMicrosoftRefreshToken,
            ProtectedMinecraftAccessToken = item.ProtectedMinecraftAccessToken,
            MinecraftTokenExpiresAt = item.MinecraftTokenExpiresAt,
            LastRefreshedAt = item.LastRefreshedAt
        }).ToList()
    };

    [GeneratedRegex("^[A-Za-z0-9_]{3,16}$")]
    private static partial Regex MojangNameRegex();
}
