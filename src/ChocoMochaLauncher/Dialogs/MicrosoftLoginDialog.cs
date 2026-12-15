using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Services;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private sealed class StageRowWidgets
    {
        public required Border BadgeHost { get; init; }
        public required TextBlock DetailText { get; init; }
        public required TextBlock MetaText { get; init; }
    }

    private bool ShowMicrosoftLoginAndTestDialog()
    {
        var body = new StackPanel();
        body.Children.Add(TextMulti("Microsoft 正版登录与链路测试", 20, FontWeights.SemiBold, StyleKeys.BrushTextPrimary));
        body.Children.Add(TextMulti(
            "使用设备代码流依次验证 Microsoft OAuth → Xbox Live → XSTS → Minecraft login_with_xbox。",
            13, FontWeights.Normal, StyleKeys.BrushTextSecondary, new Thickness(0, 4, 0, 12)));

        var configLines = new StackPanel();
        var appIdLine = Type.Mono($"应用 ID（client_id）：{MicrosoftOAuthConfig.ApplicationClientId}");
        appIdLine.Foreground = (Brush)FindResource(StyleKeys.BrushTextSecondary);
        appIdLine.TextWrapping = TextWrapping.NoWrap;
        appIdLine.TextTrimming = TextTrimming.CharacterEllipsis;
        appIdLine.ToolTip = MicrosoftOAuthConfig.ApplicationClientId;
        configLines.Children.Add(appIdLine);

        var tenantLine = Type.Mono($"OAuth 端点：/{MicrosoftOAuthConfig.AuthorityTenant}（个人 Microsoft 账户）");
        tenantLine.Foreground = (Brush)FindResource(StyleKeys.BrushTextTertiary);
        tenantLine.TextWrapping = TextWrapping.NoWrap;
        tenantLine.TextTrimming = TextTrimming.CharacterEllipsis;
        tenantLine.ToolTip = MicrosoftOAuthConfig.DeviceCodeEndpoint;
        tenantLine.Margin = new Thickness(0, 4, 0, 0);
        configLines.Children.Add(tenantLine);

        body.Children.Add(new Border
        {
            Background = (Brush)FindResource(StyleKeys.BrushCream200),
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            Padding = new Thickness(12),
            Child = configLines
        });

        // Device code display card
        var codeTitle = TextSingle("正在请求 Microsoft 设备代码…", 14, FontWeights.SemiBold, StyleKeys.BrushTextPrimary);
        var codeValue = Type.H2("--------");
        codeValue.Foreground = (Brush)FindResource(StyleKeys.BrushOrange700);
        codeValue.Margin = new Thickness(0, 4, 0, 4);
        var verifyUrlText = Type.Mono(MicrosoftOAuthConfig.DefaultVerificationUri);
        verifyUrlText.Foreground = (Brush)FindResource(StyleKeys.BrushTextSecondary);
        verifyUrlText.TextWrapping = TextWrapping.NoWrap;
        verifyUrlText.TextTrimming = TextTrimming.CharacterEllipsis;

        var copyAndOpenBtn = ActionButton("复制代码并打开登录页", "PrimaryButton", (_, _) => { });
        copyAndOpenBtn.IsEnabled = false;
        AutomationProperties.SetName(copyAndOpenBtn, "复制代码并打开 Microsoft 登录页");

        var copyOnlyBtn = ActionButton("仅复制代码", "SecondaryButton", (_, _) => { }, new Thickness(8, 0, 0, 0));
        copyOnlyBtn.IsEnabled = false;
        AutomationProperties.SetName(copyOnlyBtn, "仅复制设备代码");

        var codeActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        codeActions.Children.Add(copyAndOpenBtn);
        codeActions.Children.Add(copyOnlyBtn);

        var codeCardStack = new StackPanel();
        codeCardStack.Children.Add(codeTitle);
        codeCardStack.Children.Add(codeValue);
        codeCardStack.Children.Add(verifyUrlText);
        codeCardStack.Children.Add(codeActions);

        body.Children.Add(new Border
        {
            Background = (Brush)FindResource(StyleKeys.BrushOrange100),
            BorderBrush = (Brush)FindResource(StyleKeys.BrushOrange300),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 12, 0, 12),
            Child = codeCardStack
        });

        // 4-step pipeline tracker
        var stageSpecs = new (string Key, string Title)[]
        {
            ("microsoft_oauth", "1. Microsoft OAuth 2.0（/consumers 设备代码授权）"),
            ("xbox_live", "2. Xbox Live 身份验证（user/authenticate）"),
            ("xsts", "3. XSTS 令牌授权（xsts/authorize）"),
            ("login_with_xbox", "4. Minecraft login_with_xbox（返回 200 或 403）")
        };

        var stagesPanel = new StackPanel();
        var stageWidgets = new Dictionary<string, StageRowWidgets>(StringComparer.Ordinal);
        foreach (var (key, title) in stageSpecs)
        {
            var rowGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(TextSingle(title, 13, FontWeights.SemiBold, StyleKeys.BrushTextPrimary));
            var detail = TextSingle("等待前置步骤…", 12, FontWeights.Normal, StyleKeys.BrushTextTertiary, new Thickness(0, 4, 0, 0));
            left.Children.Add(detail);
            rowGrid.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var meta = TextSingle(string.Empty, 12, FontWeights.Normal, StyleKeys.BrushTextTertiary, new Thickness(0, 0, 8, 0));
            var badgeHost = new Border { Child = BadgeControls.Neutral("等待中") };
            right.Children.Add(meta);
            right.Children.Add(badgeHost);
            Grid.SetColumn(right, 2);
            rowGrid.Children.Add(right);

            stagesPanel.Children.Add(rowGrid);
            stageWidgets[key] = new StageRowWidgets { BadgeHost = badgeHost, DetailText = detail, MetaText = meta };
        }

        body.Children.Add(new Border
        {
            Background = (Brush)FindResource(StyleKeys.BrushCream50),
            BorderBrush = (Brush)FindResource(StyleKeys.BrushCardBorder),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Child = stagesPanel
        });

        var bannerHost = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        body.Children.Add(bannerHost);

        var dialog = CreateChocoDialogShell("Microsoft 登录与测试", 540, body);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var retryButton = ActionButton("重试", "SecondaryButton", (_, _) => { }, new Thickness(0, 0, 8, 0));
        retryButton.Visibility = Visibility.Collapsed;
        var closeButton = ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false);
        footer.Children.Add(retryButton);
        footer.Children.Add(closeButton);
        body.Children.Add(footer);

        var accountSaved = false;
        CancellationTokenSource? activeCts = null;
        MicrosoftDeviceCodePrompt? currentPrompt = null;

        void UpdateStage(string key, Border badge, string detail, string? meta = null, string detailBrush = StyleKeys.BrushTextSecondary)
        {
            if (!stageWidgets.TryGetValue(key, out var widgets)) return;
            widgets.BadgeHost.Child = badge;
            widgets.DetailText.Text = detail;
            widgets.DetailText.ToolTip = detail;
            widgets.DetailText.Foreground = (Brush)FindResource(detailBrush);
            widgets.MetaText.Text = meta ?? string.Empty;
        }

        void ResetStages()
        {
            bannerHost.Children.Clear();
            bannerHost.Visibility = Visibility.Collapsed;
            retryButton.Visibility = Visibility.Collapsed;
            closeButton.Content = "取消";
            closeButton.Style = (Style)FindResource("SecondaryButton");
            foreach (var (key, _) in stageSpecs)
                UpdateStage(key, BadgeControls.Neutral("等待中"), "等待前置步骤…", string.Empty, StyleKeys.BrushTextTertiary);
        }

        void CopyCode(bool openBrowser)
        {
            if (currentPrompt is null) return;
            try { Clipboard.SetText(currentPrompt.UserCode); } catch { }
            if (openBrowser)
            {
                var target = currentPrompt.VerificationUriComplete ?? currentPrompt.VerificationUri;
                try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
            }
        }

        copyAndOpenBtn.Click += (_, _) => CopyCode(openBrowser: true);
        copyOnlyBtn.Click += (_, _) => CopyCode(openBrowser: false);

        async Task RunFlowAsync()
        {
            activeCts?.Cancel();
            activeCts?.Dispose();
            var cts = new CancellationTokenSource();
            activeCts = cts;
            var ct = cts.Token;

            ResetStages();
            currentPrompt = null;
            copyAndOpenBtn.IsEnabled = false;
            copyOnlyBtn.IsEnabled = false;
            codeTitle.Text = "正在向 Microsoft 请求设备代码…";
            codeValue.Text = "--------";
            UpdateStage("microsoft_oauth", BadgeControls.Orange("进行中"), "正在请求设备代码…");

            try
            {
                var prompt = await _services.MicrosoftAuth.RequestDeviceCodeAsync(ct);
                currentPrompt = prompt;
                codeTitle.Text = "请打开下方网址并输入一次性登录代码：";
                codeValue.Text = prompt.UserCode;
                verifyUrlText.Text = prompt.VerificationUri;
                verifyUrlText.ToolTip = prompt.VerificationUriComplete ?? prompt.VerificationUri;
                copyAndOpenBtn.IsEnabled = true;
                copyOnlyBtn.IsEnabled = true;
                UpdateStage("microsoft_oauth", BadgeControls.Orange("等待授权"), $"请在浏览器完成登录（代码：{prompt.UserCode}）");

                var pollProgress = new Progress<string>(status =>
                    UpdateStage("microsoft_oauth", BadgeControls.Orange("等待授权"), status));
                var oauthSw = Stopwatch.StartNew();
                var msTokens = await _services.MicrosoftAuth.PollDeviceCodeTokenAsync(prompt, pollProgress, ct);
                oauthSw.Stop();

                var oauthTrace = new AuthStageTrace(
                    "microsoft_oauth",
                    "Microsoft OAuth 2.0",
                    true,
                    200,
                    oauthSw.ElapsedMilliseconds,
                    "已成功获取 Microsoft OAuth 访问令牌");
                UpdateStage("microsoft_oauth", BadgeControls.Success("HTTP 200"), oauthTrace.Detail, $"{oauthSw.ElapsedMilliseconds} ms");
                UpdateStage("xbox_live", BadgeControls.Orange("进行中"), "正在验证 Xbox Live 令牌…");

                var stageProgress = new Progress<AuthStageTrace>(trace =>
                {
                    var ms = $"{trace.ElapsedMs} ms";
                    if (trace.StageKey == "login_with_xbox" && trace.HttpStatusCode == 403)
                    {
                        UpdateStage(trace.StageKey, BadgeControls.Warning("HTTP 403"), trace.Detail, ms, StyleKeys.BrushTextPrimary);
                        return;
                    }
                    var badge = trace.Succeeded
                        ? BadgeControls.Success(trace.HttpStatusCode is int code ? $"HTTP {code}" : "成功")
                        : BadgeControls.Danger(trace.HttpStatusCode is int errCode ? $"HTTP {errCode}" : "失败");
                    UpdateStage(trace.StageKey, badge, trace.Detail, ms,
                        trace.Succeeded ? StyleKeys.BrushTextSecondary : StyleKeys.BrushDanger);

                    if (trace.Succeeded && trace.StageKey == "xbox_live")
                        UpdateStage("xsts", BadgeControls.Orange("进行中"), "正在请求 XSTS 令牌…");
                    else if (trace.Succeeded && trace.StageKey == "xsts")
                        UpdateStage("login_with_xbox", BadgeControls.Orange("进行中"), "正在调用 login_with_xbox…");
                });

                var chain = await _services.MicrosoftAuth.CompleteChainFromMicrosoftTokenAsync(msTokens, stageProgress, oauthTrace, ct);

                if (chain.Outcome == MicrosoftAuthOutcome.Authenticated
                    && chain.Profile is not null
                    && chain.MicrosoftTokens is not null
                    && !string.IsNullOrWhiteSpace(chain.MinecraftAccessToken))
                {
                    await _services.Accounts.AddOrUpdateMicrosoftAccountAsync(
                        chain.Profile,
                        chain.MicrosoftTokens,
                        chain.MinecraftAccessToken,
                        chain.MinecraftTokenExpiresAt ?? DateTimeOffset.UtcNow.AddHours(20),
                        setActive: true,
                        cancellationToken: ct);
                    accountSaved = true;
                    bannerHost.Children.Add(ChocoBanner.Create(
                        BannerTone.Success,
                        $"已登录 Microsoft 正版账户「{chain.Profile.Username}」",
                        $"UUID：{chain.Profile.ParsedUuid:D} · 令牌已使用 Windows DPAPI 加密保存。"));
                    bannerHost.Visibility = Visibility.Visible;
                    closeButton.Content = "完成";
                    closeButton.Style = (Style)FindResource("PrimaryButton");
                }
                else if (chain.Outcome == MicrosoftAuthOutcome.LoginWithXboxForbidden)
                {
                    bannerHost.Children.Add(ChocoBanner.Create(
                        BannerTone.Success,
                        "测试成功：OAuth → Xbox Live → XSTS 已打通（login_with_xbox 返回 403）",
                        "前三步全部成功，login_with_xbox 返回 HTTP 403 符合 Mojang 审核前预期；未伪造游戏账户。"));
                    bannerHost.Visibility = Visibility.Visible;
                    closeButton.Content = "完成";
                    closeButton.Style = (Style)FindResource("PrimaryButton");
                    retryButton.Visibility = Visibility.Visible;
                }
                else if (chain.Outcome != MicrosoftAuthOutcome.Cancelled)
                {
                    bannerHost.Children.Add(ChocoBanner.Create(
                        BannerTone.Danger,
                        chain.Summary,
                        chain.ErrorDetail ?? "请检查网络或账户 Xbox Live 设置后重试。"));
                    bannerHost.Visibility = Visibility.Visible;
                    retryButton.Visibility = Visibility.Visible;
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled by user or retry.
            }
            catch (Exception ex)
            {
                var failedKey = ex is MicrosoftAuthException mae ? mae.StageKey : "microsoft_oauth";
                var codeText = ex is MicrosoftAuthException { HttpStatusCode: int c } ? $"HTTP {c}" : "失败";
                UpdateStage(failedKey, BadgeControls.Danger(codeText), ex.Message, null, StyleKeys.BrushDanger);
                bannerHost.Children.Add(ChocoBanner.Create(BannerTone.Danger, "Microsoft 登录或测试失败", ex.Message));
                bannerHost.Visibility = Visibility.Visible;
                retryButton.Visibility = Visibility.Visible;
            }
        }

        retryButton.Click += async (_, _) =>
        {
            try { await RunFlowAsync(); }
            catch (Exception ex) { ShowToast($"重试失败：{ex.Message}", BannerTone.Danger); }
        };

        dialog.Loaded += async (_, _) =>
        {
            try { await RunFlowAsync(); }
            catch (Exception ex) { ShowToast($"无法启动 Microsoft 登录：{ex.Message}", BannerTone.Danger); }
        };

        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) dialog.DialogResult = accountSaved;
        };

        dialog.Closed += (_, _) =>
        {
            try { activeCts?.Cancel(); } catch { }
            activeCts?.Dispose();
            activeCts = null;
        };

        ShowChocoModal(dialog);
        return accountSaved;
    }
}
