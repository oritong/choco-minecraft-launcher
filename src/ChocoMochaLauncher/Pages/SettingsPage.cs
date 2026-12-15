using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ChocoMochaLauncher.AI;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using ChocoMochaLauncher.Services.Java;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private UIElement BuildSettingsPage()
    {
        _settingsSection = _services.Settings.LastSettingsSection;
        var root = new Grid();
        var navigationColumn = new ColumnDefinition { Width = new GridLength(ActualWidth < 1100 ? 168 : 200) };
        root.ColumnDefinitions.Add(navigationColumn);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.SizeChanged += (_, _) => navigationColumn.Width = new GridLength(ActualWidth < 1100 ? 168 : 200);

        var navigation = new StackPanel { Margin = new Thickness(32, 28, 0, 0) };
        var navigationItems = new List<(Button Button, Border Accent, TextBlock Label)>();
        var contentHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        _settingsContentHost = contentHost;
        var sections = new[]
        {
            (SettingsSection.General, "通用"),
            (SettingsSection.Appearance, "外观"),
            (SettingsSection.Java, "Java"),
            (SettingsSection.Download, "下载"),
            (SettingsSection.Launcher, "启动器"),
            (SettingsSection.About, "关于")
        };
        void RenderSection()
        {
            foreach (var (button, accent, labelBlock) in navigationItems)
            {
                var selected = Equals(button.Tag, _settingsSection);
                var foreground = (Brush)FindResource(selected ? "BrushOrange700" : "BrushCocoa600");
                button.Background = selected ? (Brush)FindResource("BrushOrange100") : Brushes.Transparent;
                button.Foreground = foreground;
                labelBlock.Foreground = foreground;
                labelBlock.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium;
                accent.Opacity = selected ? 1 : 0;
            }

            contentHost.Content = _settingsSection switch
            {
                SettingsSection.General => BuildGeneralSettingsSection(),
                SettingsSection.Appearance => BuildAppearanceSettingsSection(),
                SettingsSection.Download => BuildDownloadsSettingsSection(),
                SettingsSection.About => BuildAboutSettingsSection(),
                SettingsSection.Java => BuildJavaSettingsSection(),
                SettingsSection.Launcher => BuildLauncherSettingsSection(),
                _ => BuildAboutSettingsSection()
            };
            if (_settingsSection == SettingsSection.General && !_vsCodeInitialScanStarted
                && _services.VsCodeLocator.GetSnapshot().LastCheckedUtc is null)
            {
                _vsCodeInitialScanStarted = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_currentPage == LauncherPage.Settings && _settingsSection == SettingsSection.General)
                        _ = DetectVsCodeSettingsAsync(showToast: false);
                }), DispatcherPriority.Background);
            }
            if (_settingsSection == SettingsSection.Java && !_javaInitialScanStarted
                && (_services.Settings.Java.ListVersion < 1 || _services.JavaManager.Entries.Count == 0))
            {
                _javaInitialScanStarted = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_currentPage == LauncherPage.Settings && _settingsSection == SettingsSection.Java)
                        _ = ScanJavaSettingsAsync(showToast: false);
                }), DispatcherPriority.Background);
            }
        }
        foreach (var (section, label) in sections)
        {
            var itemGrid = new Grid();
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            itemGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var accent = new Border { Background = (Brush)FindResource("BrushOrange500"), Opacity = 0, CornerRadius = new CornerRadius(2) };
            itemGrid.Children.Add(accent);
            var labelText = TextSingle(label, 14, FontWeights.Medium, "BrushCocoa600", new Thickness(12, 0, 0, 0));
            Grid.SetColumn(labelText, 1);
            itemGrid.Children.Add(labelText);
            var button = new Button
            {
                Content = itemGrid,
                Height = 36,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 4),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)FindResource("BrushCocoa600"),
                Tag = section,
                Cursor = Cursors.Hand,
                ToolTip = label
            };
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                _settingsSection = section;
                _ = _services.Settings.SaveLastSettingsSectionAsync(section);
                RenderSection();
                Dispatcher.BeginInvoke(new Action(() => _settingsPageScrollViewer?.ScrollToTop()), DispatcherPriority.Loaded);
            };
            KeyboardNavigation.SetIsTabStop(button, true);
            navigationItems.Add((button, accent, labelText));
            navigation.Children.Add(button);
        }
        Grid.SetColumn(navigation, 0);
        root.Children.Add(navigation);
        _settingsPageScrollViewer = ScrollFactories.ChocoPage(contentHost);
        // Grid positions its direct children, so the wrapping scroll viewer owns the column.
        Grid.SetColumn(_settingsPageScrollViewer, 2);
        root.Children.Add(_settingsPageScrollViewer);
        RenderSection();
        return root;
    }

    private UIElement BuildAboutSettingsSection()
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("关于", 24, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 16)));
        AddAboutSettingsContent(content);
        return content;
    }

    private UIElement BuildDownloadsSettingsSection()
    {
        var content = NewPageContent();
        var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.Children.Add(TextSingle("下载", 24, FontWeights.SemiBold, "BrushTextPrimary"));
        var reset = ActionButton("恢复默认", "SecondaryButton", async (_, _) =>
        {
            await _services.DownloadSettings.SaveAsync(LauncherDownloadSettings.Defaults());
            PageHost.Content = BuildSettingsPage();
            ShowToast("下载来源设置已恢复默认");
        });
        Grid.SetColumn(reset, 1);
        heading.Children.Add(reset);
        content.Children.Add(heading);
        var policies = new[]
        {
            new SettingOption<DownloadPolicy>("尽量使用镜像源（可能缺少刚刚更新的版本）", DownloadPolicy.PreferMirror),
            new SettingOption<DownloadPolicy>("优先使用官方源，在加载缓慢时换用镜像源", DownloadPolicy.OfficialWithMirrorFallback),
            new SettingOption<DownloadPolicy>("尽量使用官方源", DownloadPolicy.PreferOfficial)
        };
        var fileNames = new[]
        {
            new SettingOption<int>("【机械动力】create-1.21.1-6.0.4.jar", 0),
            new SettingOption<int>("[机械动力] create-1.21.1-6.0.4.jar", 1),
            new SettingOption<int>("机械动力-create-1.21.1-6.0.4.jar", 2),
            new SettingOption<int>("create-1.21.1-6.0.4-机械动力.jar", 3),
            new SettingOption<int>("create-1.21.1-6.0.4.jar", 4)
        };
        var downloadSettings = _services.DownloadSettings.Current;
        var preferenceRows = new StackPanel();
        preferenceRows.Children.Add(DownloadPreferenceRow("文件下载源", "客户端、库、资源文件与加载器文件", policies, downloadSettings.FileSource,
            async value => { downloadSettings.FileSource = value; await _services.DownloadSettings.SaveAsync(downloadSettings); }));
        preferenceRows.Children.Add(DownloadPreferenceRow("版本列表源", "Minecraft 与加载器版本清单", policies, downloadSettings.VersionSource,
            async value => { downloadSettings.VersionSource = value; await _services.DownloadSettings.SaveAsync(downloadSettings); }));
        preferenceRows.Children.Add(DownloadPreferenceRow("社区资源来源", "Modrinth / CurseForge 搜索与项目信息", policies, downloadSettings.CommunitySource,
            async value => { downloadSettings.CommunitySource = value; await _services.DownloadSettings.SaveAsync(downloadSettings); }));
        var apiRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        apiRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        apiRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var apiConfigured = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CHOCO_CURSEFORGE_API_KEY")) || !string.IsNullOrWhiteSpace(downloadSettings.ProtectedCurseForgeApiKey);
        var apiLabel = new StackPanel();
        var apiTitleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        apiTitleRow.Children.Add(TextMulti("CurseForge API Key（可选）", 14, FontWeights.SemiBold, "BrushTextPrimary"));
        apiTitleRow.Children.Add(apiConfigured
            ? BadgeControls.Success("已配置")
            : BadgeControls.Neutral("使用默认镜像"));
        if (apiTitleRow.Children[1] is Border apiBadge) apiBadge.Margin = new Thickness(8, 0, 0, 0);
        apiLabel.Children.Add(apiTitleRow);
        apiLabel.Children.Add(TextMulti(apiConfigured ? "当前用户已配置 Key；Key 仅发送给官方 API。" : "未配置时使用只读镜像；Key 仅发送给官方 API。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        apiRow.Children.Add(apiLabel);
        var apiInput = new PasswordBox { Height = 40, Tag = "输入 CurseForge API Key…", ToolTip = "输入后保存为 Windows DPAPI 保护值" };
        var apiVisibleInput = new TextBox { Height = 40, Tag = "输入 CurseForge API Key…", Visibility = Visibility.Collapsed, ToolTip = "输入后保存为 Windows DPAPI 保护值" };
        var showApi = new CheckBox { Content = "显示", Style = (Style)FindResource("ChocoCheckBox"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        showApi.Checked += (_, _) => { apiVisibleInput.Text = apiInput.Password; apiInput.Visibility = Visibility.Collapsed; apiVisibleInput.Visibility = Visibility.Visible; };
        showApi.Unchecked += (_, _) => { apiInput.Password = apiVisibleInput.Text; apiVisibleInput.Visibility = Visibility.Collapsed; apiInput.Visibility = Visibility.Visible; };
        var apiActions = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        apiActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var index = 0; index < 3; index++) apiActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        apiActions.Children.Add(apiInput);
        apiActions.Children.Add(apiVisibleInput);
        Grid.SetColumn(showApi, 1);
        apiActions.Children.Add(showApi);
        var saveApi = ActionButton("保存", "SecondaryButton", async (_, _) =>
        {
            try
            {
                var secret = apiVisibleInput.Visibility == Visibility.Visible ? apiVisibleInput.Text : apiInput.Password;
                if (string.IsNullOrWhiteSpace(secret)) { ShowToast("输入 API Key 后再保存"); return; }
                downloadSettings.ProtectedCurseForgeApiKey = CurseForgeCatalog.Protect(secret.Trim());
                await _services.DownloadSettings.SaveAsync(downloadSettings);
                apiInput.Clear();
                apiVisibleInput.Clear();
                ShowToast("CurseForge Key 已保护保存");
            }
            catch (Exception exception) { ShowChocoMessage("保存 API Key 失败", exception.Message); }
        }, new Thickness(8, 0, 0, 0));
        Grid.SetColumn(saveApi, 2);
        apiActions.Children.Add(saveApi);
        var clearApi = ActionButton("清除", "SecondaryButton", async (_, _) =>
        {
            downloadSettings.ProtectedCurseForgeApiKey = null;
            await _services.DownloadSettings.SaveAsync(downloadSettings);
            apiInput.Clear(); apiVisibleInput.Clear();
            ShowToast("已清除本机 CurseForge Key");
        }, new Thickness(8, 0, 0, 0));
        Grid.SetColumn(clearApi, 3);
        apiActions.Children.Add(clearApi);
        Grid.SetRow(apiActions, 1); apiRow.Children.Add(apiActions);
        preferenceRows.Children.Add(apiRow);
        preferenceRows.Children.Add(DownloadPreferenceRow("文件名格式", "仅影响社区资源默认文件名", fileNames, downloadSettings.FileNameFormat,
            async value => { downloadSettings.FileNameFormat = value; await _services.DownloadSettings.SaveAsync(downloadSettings); }));
        content.Children.Add(Card(preferenceRows, new Thickness(20)));
        content.Children.Add(TextMulti("新设置只影响之后开始的请求；正在下载的文件会按原来源策略完成。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(4, 8, 0, 0)));
        return content;
    }

    private void AddAboutSettingsContent(StackPanel content)
    {
        var about = new Border { Style = (Style)FindResource("CardBorder"), Padding = new Thickness(24) };
        var aboutGrid = new Grid();
        aboutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        aboutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        aboutGrid.Children.Add(PixelMark(52));
        var aboutText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        aboutText.Children.Add(TextSingle("Choco Mocha Launcher", 16, FontWeights.Bold, "BrushTextPrimary"));
        aboutText.Children.Add(TextMulti("Windows 桌面端 · .NET 9 WPF · 版本 0.1.0", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(aboutText, 1);
        aboutGrid.Children.Add(aboutText);
        about.Child = aboutGrid;
        content.Children.Add(about);

        content.Children.Add(SectionHeading("功能状态", null, null, null, new Thickness(0, 24, 0, 12)));
        var status = new StackPanel();
        status.Children.Add(StatusRow("桌面界面与主题", "浅色 / 深色主题、亚克力 / 云母 / 纯色与背景图已就绪", "BrushSuccess"));
        status.Children.Add(StatusRow("实例库与资源管理", "多目录扫描、独立设置、Mod / 资源包 / 光影 / 存档管理与回收站删除", "BrushSuccess"));
        status.Children.Add(StatusRow("Minecraft 原版安装", "Mojang 清单、官方/镜像回退与原子提交已接入", "BrushSuccess"));
        status.Children.Add(StatusRow("加载器安装", "Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine（含 Patcher 校验）已接入", "BrushSuccess"));
        status.Children.Add(StatusRow("社区资源与下载队列", "Modrinth + CurseForge 混合搜索、Range 分段与持久化续传队列已接入", "BrushSuccess"));
        status.Children.Add(StatusRow("Java 运行时管理", "5 路自动扫描、PE 架构识别与全局/实例两级选择已接入", "BrushSuccess"));
        status.Children.Add(StatusRow("Minecraft 启动", "已接入 HMCL 启动核心（离线启动 / 脚本导出 / 崩溃分析）", "BrushSuccess"));
        status.Children.Add(StatusRow("账户与登录", "离线账户与 Microsoft OAuth（Xbox Live / XSTS / DPAPI）已接入", "BrushSuccess"));
        status.Children.Add(StatusRow("AI 服务", "接口已预留 · 未连接", "BrushWarning"));
        content.Children.Add(Card(status, new Thickness(20)));

        content.Children.Add(SectionHeading("声明", null, null, null, new Thickness(0, 24, 0, 12)));
        content.Children.Add(InfoCard("非官方产品", "本产品为非官方第三方启动器，与 Mojang Studios 及 Microsoft 无关联。\nNOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.", "BrushCream200"));
    }

    private UIElement DownloadPreferenceRow<T>(string title, string description, IReadOnlyList<SettingOption<T>> options, T selected, Func<T, Task> save)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(TextMulti(title, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        label.Children.Add(TextMulti(description, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        grid.Children.Add(label);
        var combo = new ComboBox
        {
            ItemsSource = options,
            ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"),
            SelectedValuePath = nameof(SettingOption<T>.Value),
            SelectedValue = selected,
            Style = (Style)FindResource("ChocoComboBox"),
            ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"),
            Height = 40,
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.SizeChanged += (_, _) =>
        {
            var compact = grid.ActualWidth < 600;
            Grid.SetColumnSpan(label, compact ? 3 : 1);
            Grid.SetRow(combo, compact ? 1 : 0);
            Grid.SetColumn(combo, compact ? 0 : 2);
            Grid.SetColumnSpan(combo, compact ? 3 : 1);
            combo.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        };
        combo.SelectionChanged += async (_, _) =>
        {
            if (combo.SelectedValue is not T value) return;
            try { await save(value); }
            catch (Exception exception) { ShowChocoMessage("设置保存失败", exception.Message); }
        };
        Grid.SetColumn(combo, 2);
        grid.Children.Add(combo);
        return grid;
    }

    private UIElement BuildAiPage(IReadOnlyList<LauncherProfile> profiles)
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("AI 接入预留", 24, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        content.Children.Add(TextMulti("当前助手处于离线占位状态。代码中已定义模型、上下文和受控操作接口。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 16)));

        var statusGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 16) };
        statusGrid.Children.Add(InfoCard("模型服务", _services.AiAssistant.IsConfigured ? _services.AiAssistant.ProviderName : "未配置 · 无网络请求", "BrushOrange100", new Thickness(0, 0, 12, 0)));
        statusGrid.Children.Add(InfoCard("上下文", $"仅本地实例名称摘要 · {profiles.Count} 个配置", "BrushCream200", new Thickness(0, 0, 12, 0)));
        statusGrid.Children.Add(InfoCard("AI 操作", "当前无可执行操作 · 预留确认边界", "BrushOrange100", new Thickness(0)));
        content.Children.Add(statusGrid);

        var chat = new Border { Style = (Style)FindResource("CardBorder"), Padding = new Thickness(20) };
        var chatStack = new StackPanel();
        chatStack.Children.Add(TextMulti("对话预览", 16, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        var messages = new StackPanel();
        messages.Children.Add(Bubble("Choco AI", "AI 服务尚未配置。此页面使用离线占位接口，不会把消息发送到网络。", "BrushCream200"));
        chatStack.Children.Add(messages);

        var input = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Tag = "输入测试消息，点击右侧按钮发送到本地占位助手…",
            Height = 76,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(12, 8, 12, 8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 12, 0, 8),
            ToolTip = "输入内容仅交给当前本地占位服务"
        };
        chatStack.Children.Add(input);
        Button? send = null;
        send = ActionButton("发送测试消息", "PrimaryButton", async (_, _) =>
        {
            var message = input.Text.Trim();
            if (message.Length == 0)
            {
                ShowToast("先写一句测试消息。");
                return;
            }

            if (send is null)
            {
                return;
            }

            send.IsEnabled = false;
            try
            {
                var context = await _services.AiContextProvider.CreateSnapshotAsync("AI 助手");
                var response = await _services.AiAssistant.SendAsync(new AiRequest(message, context));
                messages.Children.Add(Bubble("你", message, "BrushOrange100"));
                messages.Children.Add(Bubble("Choco AI", response.Message, "BrushCream200"));
                input.Clear();
            }
            catch (Exception exception)
            {
                ShowToast($"请求没有完成：{exception.Message}");
            }
            finally
            {
                send.IsEnabled = true;
            }
        });
        send.HorizontalAlignment = HorizontalAlignment.Right;
        chatStack.Children.Add(send);
        chat.Child = chatStack;
        content.Children.Add(chat);

        content.Children.Add(InfoCard("安全边界", "后续模型只能收到用户明确允许的上下文摘要。建议、下载、删除或启动等动作必须通过白名单接口，并在执行前由用户确认。", "BrushCream200", new Thickness(0, 16, 0, 0)));
        return ScrollPage(content);
    }

    private UIElement BuildStorageErrorPage(string message)
    {
        var content = NewPageContent();
        content.Children.Add(TextMulti(message.StartsWith("无法创建默认目录", StringComparison.Ordinal)
            ? "无法创建默认目录"
            : "本地实例数据暂时无法读取", 22, FontWeights.SemiBold, "BrushDanger"));
        content.Children.Add(TextMulti(message, 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        return ScrollPage(content);
    }

}
