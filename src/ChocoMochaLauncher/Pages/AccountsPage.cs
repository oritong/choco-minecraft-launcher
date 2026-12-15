using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private UIElement BuildAccountsPage()
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("账户管理", 24, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        content.Children.Add(TextMulti("支持离线账户与 Microsoft 正版 OAuth 登录；所有正版令牌通过 Windows DPAPI 加密保存，不写入明文。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 20)));

        var accounts = _services.Accounts.Accounts;
        var active = _services.Accounts.ActiveAccount;

        // Add offline account card
        var form = new StackPanel();
        form.Children.Add(TextSingle("添加离线账户", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        form.Children.Add(TextMulti("UUID 默认按 HMCL / Minecraft 离线规则（OfflinePlayer:<名称> 的 MD5 v3 UUID）自动生成，也可填写自定义 UUID。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 12)));

        var inputs = new Grid();
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameCol = new StackPanel();
        nameCol.Children.Add(TextSingle("玩家名称", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 0, 0, 4)));
        var nameInput = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Tag = "例如 Steve（不含空格）",
            MaxLength = 32,
            ToolTip = "输入离线游戏玩家名称"
        };
        AutomationProperties.SetName(nameInput, "离线玩家名称");
        nameCol.Children.Add(nameInput);
        inputs.Children.Add(nameCol);

        var uuidCol = new StackPanel();
        uuidCol.Children.Add(TextSingle("自定义 UUID（可选）", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 0, 0, 4)));
        var uuidInput = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Tag = "留空则自动计算",
            MaxLength = 36,
            ToolTip = "标准 36 位或 32 位 UUID（可选）"
        };
        AutomationProperties.SetName(uuidInput, "自定义 UUID");
        uuidCol.Children.Add(uuidInput);
        Grid.SetColumn(uuidCol, 2);
        inputs.Children.Add(uuidCol);

        var addButton = ActionButton("添加并设为当前", "PrimaryButton", async (_, _) =>
        {
            try
            {
                var created = await _services.Accounts.AddOfflineAccountAsync(nameInput.Text, uuidInput.Text, setActive: true);
                UpdateSidebarAccountUi();
                ShowToast($"已切换当前离线账户为「{created.Username}」", BannerTone.Success);
                await NavigateAsync(LauncherPage.Accounts);
            }
            catch (Exception exception)
            {
                ShowToast(exception.Message, BannerTone.Warning);
            }
        });
        addButton.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(addButton, 4);
        inputs.Children.Add(addButton);
        form.Children.Add(inputs);

        var preview = Type.Mono("自动 UUID：输入玩家名称后预览");
        preview.Foreground = (Brush)FindResource("BrushTextTertiary");
        preview.Margin = new Thickness(0, 8, 0, 0);
        preview.TextWrapping = TextWrapping.NoWrap;
        preview.TextTrimming = TextTrimming.CharacterEllipsis;
        void UpdateUuidPreview()
        {
            var raw = nameInput.Text.Trim();
            if (raw.Length == 0)
            {
                preview.Text = "自动 UUID：输入玩家名称后预览";
                preview.Foreground = (Brush)FindResource("BrushTextTertiary");
                return;
            }
            var computed = HmclAuthInfo.ComputeOfflineUuid(raw).ToString("D");
            var suffix = AccountManager.IsStandardMojangUsername(raw) ? string.Empty : " · 提示：非标准 3–16 位英文数字名在部分服务器可能受限";
            preview.Text = $"自动 UUID：{computed}{suffix}";
            preview.Foreground = (Brush)FindResource(AccountManager.IsStandardMojangUsername(raw) ? "BrushTextSecondary" : "BrushWarning");
        }
        nameInput.TextChanged += (_, _) => UpdateUuidPreview();
        nameInput.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                addButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        };
        form.Children.Add(preview);
        content.Children.Add(Card(form, new Thickness(20), new Thickness(0, 0, 0, 20)));

        // Saved accounts list
        content.Children.Add(SectionHeading("已保存的账户", $"{accounts.Count} 个", null, null));
        if (accounts.Count == 0)
        {
            content.Children.Add(EmptyCard("还没有账户", "可在上方添加离线账户，或在下方登录 Microsoft 正版账户；也可以直接点击实例「启动」按提示快速填写。", null, null));
        }
        else
        {
            var list = new StackPanel();
            foreach (var account in accounts)
            {
                var isSelected = active is not null && string.Equals(active.Id, account.Id, StringComparison.OrdinalIgnoreCase);
                list.Children.Add(BuildAccountRow(account, isSelected));
            }
            content.Children.Add(Card(list, new Thickness(16), new Thickness(0, 0, 0, 20)));
        }

        // Microsoft OAuth 2.0 card
        content.Children.Add(SectionHeading("Microsoft 正版账户", "OAuth 已配置", null, null, new Thickness(0, 20, 0, 12)));
        var msStack = new Grid();
        msStack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        msStack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        msStack.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var msText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        msText.Children.Add(TextSingle("Microsoft OAuth 2.0（设备代码流）", 14, FontWeights.SemiBold, "BrushTextPrimary"));
        msText.Children.Add(TextMulti("已接入微软 OAuth → Xbox Live → XSTS → Minecraft login_with_xbox 完整链路，令牌使用系统 DPAPI 加密保护。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 4)));
        var appMeta = Type.Mono($"应用 ID：{MicrosoftOAuthConfig.ApplicationClientId} · 端点：/{MicrosoftOAuthConfig.AuthorityTenant}");
        appMeta.Foreground = (Brush)FindResource("BrushTextTertiary");
        appMeta.TextWrapping = TextWrapping.NoWrap;
        appMeta.TextTrimming = TextTrimming.CharacterEllipsis;
        appMeta.ToolTip = $"应用 ID：{MicrosoftOAuthConfig.ApplicationClientId}\nOAuth 端点：/{MicrosoftOAuthConfig.AuthorityTenant}";
        msText.Children.Add(appMeta);
        msStack.Children.Add(msText);
        var login = ActionButton("登录 / 测试链路", "PrimaryButton", async (_, _) =>
        {
            try
            {
                var saved = ShowMicrosoftLoginAndTestDialog();
                if (saved)
                {
                    UpdateSidebarAccountUi();
                    ShowToast("已添加并切换为 Microsoft 正版账户", BannerTone.Success);
                    await NavigateAsync(LauncherPage.Accounts);
                }
            }
            catch (Exception exception)
            {
                ShowToast($"Microsoft 登录失败：{exception.Message}", BannerTone.Danger);
            }
        });
        AutomationProperties.SetName(login, "登录或测试 Microsoft 正版 OAuth 链路");
        login.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(login, 2);
        msStack.Children.Add(login);
        content.Children.Add(Card(msStack, new Thickness(20)));
        return ScrollPage(content);
    }

    private UIElement BuildAccountRow(LauncherAccount account, bool isSelected)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var initial = account.Username.Length > 0 ? account.Username[..1].ToUpperInvariant() : "P";
        var avatar = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Background = (Brush)FindResource(isSelected ? "BrushOrange500" : "BrushOrange200"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = TextSingle(initial, 16, FontWeights.Bold, isSelected ? "BrushTextOnDark" : "BrushOrange700")
        };
        if (avatar.Child is TextBlock tb) tb.HorizontalAlignment = HorizontalAlignment.Center;
        row.Children.Add(avatar);

        var isMicrosoft = account.Kind == AccountKind.Microsoft;
        var kindLabel = isMicrosoft ? "Microsoft" : "离线";
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(TextSingle(account.Username, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        var typeBadge = isMicrosoft ? BadgeControls.Orange("Microsoft") : BadgeControls.Neutral("离线");
        typeBadge.Margin = new Thickness(8, 0, 0, 0);
        titleRow.Children.Add(typeBadge);
        if (isSelected)
        {
            var selectedBadge = BadgeControls.Success("当前使用");
            selectedBadge.Margin = new Thickness(8, 0, 0, 0);
            titleRow.Children.Add(selectedBadge);
        }
        info.Children.Add(titleRow);

        var uuidLine = Type.Mono(account.ParsedUuid.ToString("D"));
        uuidLine.Foreground = (Brush)FindResource("BrushTextSecondary");
        uuidLine.TextWrapping = TextWrapping.NoWrap;
        uuidLine.TextTrimming = TextTrimming.CharacterEllipsis;
        uuidLine.ToolTip = account.ParsedUuid.ToString("D");
        uuidLine.Margin = new Thickness(0, 4, 0, 0);
        info.Children.Add(uuidLine);
        Grid.SetColumn(info, 2);
        row.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (isMicrosoft)
        {
            actions.Children.Add(ActionButton("刷新凭据", "SecondaryButton", async (_, _) =>
            {
                try
                {
                    await _services.Accounts.ResolveAuthInfoAsync(account, forceRefresh: true);
                    ShowToast($"已刷新 Microsoft 账户「{account.Username}」的令牌", BannerTone.Success);
                    await NavigateAsync(LauncherPage.Accounts);
                }
                catch (Exception exception)
                {
                    ShowToast($"刷新凭据失败：{exception.Message}", BannerTone.Danger);
                }
            }, new Thickness(0, 0, 8, 0)));
        }
        if (!isSelected)
        {
            actions.Children.Add(ActionButton("设为当前", "SecondaryButton", async (_, _) =>
            {
                try
                {
                    await _services.Accounts.SelectAccountAsync(account.Id);
                    UpdateSidebarAccountUi();
                    ShowToast($"已切换到{kindLabel}账户「{account.Username}」", BannerTone.Success);
                    await NavigateAsync(LauncherPage.Accounts);
                }
                catch (Exception exception)
                {
                    ShowToast($"切换账户失败：{exception.Message}", BannerTone.Danger);
                }
            }, new Thickness(0, 0, 8, 0)));
        }

        actions.Children.Add(ActionButton("删除", "SecondaryButton", async (_, _) =>
        {
            if (!ShowChocoConfirm($"移除{kindLabel}账户", $"确定要移除{kindLabel}账户「{account.Username}」吗？不会影响任何游戏存档。")) return;
            try
            {
                await _services.Accounts.RemoveAccountAsync(account.Id);
                UpdateSidebarAccountUi();
                ShowToast($"已移除{kindLabel}账户「{account.Username}」");
                await NavigateAsync(LauncherPage.Accounts);
            }
            catch (Exception exception)
            {
                ShowToast($"移除账户失败：{exception.Message}", BannerTone.Danger);
            }
        }));
        Grid.SetColumn(actions, 4);
        row.Children.Add(actions);

        var card = new Border
        {
            Background = (Brush)FindResource(isSelected ? "BrushOrange100" : "BrushCream50"),
            BorderBrush = (Brush)FindResource(isSelected ? "BrushOrange400" : "BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            Focusable = true,
            Child = row
        };
        return card;
    }

    private void UpdateSidebarAccountUi()
    {
        var active = _services.Accounts.ActiveAccount;
        if (active is null)
        {
            SidebarAccountButton.ToolTip = "账户状态：未登录";
            SidebarAvatarText.Text = "C";
            SidebarAccountName.Text = "未登录";
            SidebarAccountStatus.Text = "点击添加或管理离线账户";
            if (HeaderAccountButton is not null) HeaderAccountButton.ToolTip = "账户";
            if (HeaderAvatarText is not null) HeaderAvatarText.Text = "C";
            return;
        }

        var initial = active.Username.Length > 0 ? active.Username[..1].ToUpperInvariant() : "P";
        var isMicrosoft = active.Kind == AccountKind.Microsoft;
        SidebarAccountButton.ToolTip = isMicrosoft
            ? $"当前 Microsoft 账户：{active.Username}"
            : $"当前离线账户：{active.Username}";
        SidebarAvatarText.Text = initial;
        SidebarAccountName.Text = active.Username;
        SidebarAccountStatus.Text = isMicrosoft ? "Microsoft 正版 · 可启动" : "离线账户 · 可启动";
        if (HeaderAccountButton is not null)
            HeaderAccountButton.ToolTip = $"账户：{active.Username}（{(isMicrosoft ? "Microsoft" : "离线")}）";
        if (HeaderAvatarText is not null) HeaderAvatarText.Text = initial;
    }

    private async Task<HmclAuthInfo?> ResolveOrPromptAuthAsync()
    {
        var active = _services.Accounts.ActiveAccount;
        if (active is not null)
        {
            try
            {
                return await _services.Accounts.ResolveAuthInfoAsync(active);
            }
            catch (Exception exception)
            {
                ShowToast($"账户「{active.Username}」凭据刷新失败：{exception.Message}", BannerTone.Danger);
                return null;
            }
        }

        var body = new StackPanel();
        body.Children.Add(TextMulti("输入离线玩家名称", 20, FontWeights.SemiBold, "BrushTextPrimary"));
        body.Children.Add(TextMulti("当前尚未添加账户。输入一个离线名称即可通过 HMCL 启动核心启动游戏（UUID 自动按 OfflinePlayer 规则生成）。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 12)));

        var nameInput = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Text = "Player",
            Tag = "例如 Steve（不含空格）",
            MaxLength = 32
        };
        body.Children.Add(nameInput);

        var saveCheck = new CheckBox
        {
            Content = "保存为当前默认离线账户",
            IsChecked = true,
            Foreground = (Brush)FindResource("BrushTextPrimary"),
            Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(saveCheck);

        var validation = TextMulti("后续可在左侧「账户」页随时切换或管理离线账户。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0));
        body.Children.Add(validation);

        var dialog = CreateChocoDialogShell("快速离线启动", 480, body);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        footer.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false));
        Button? ok = null;
        ok = ActionButton("继续启动", "PrimaryButton", (_, _) =>
        {
            var err = AccountManager.ValidateOfflineUsername(nameInput.Text);
            if (err is not null)
            {
                validation.Text = err;
                validation.Foreground = (Brush)FindResource("BrushDanger");
                nameInput.Focus();
                return;
            }
            dialog.Tag = (nameInput.Text.Trim(), saveCheck.IsChecked == true);
            dialog.DialogResult = true;
        }, new Thickness(8, 0, 0, 0));
        footer.Children.Add(ok);
        body.Children.Add(footer);

        dialog.Loaded += (_, _) => { nameInput.Focus(); nameInput.SelectAll(); };
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) dialog.DialogResult = false;
            else if (args.Key == Key.Enter) ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };

        if (ShowChocoModal(dialog) != true || dialog.Tag is not ValueTuple<string, bool> result)
            return null;

        if (result.Item2)
        {
            var saved = await _services.Accounts.AddOfflineAccountAsync(result.Item1, setActive: true);
            UpdateSidebarAccountUi();
            return _services.Accounts.CreateAuthInfo(saved);
        }
        return HmclAuthInfo.CreateOffline(result.Item1);
    }
}
