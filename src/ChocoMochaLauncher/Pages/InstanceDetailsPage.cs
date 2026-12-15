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
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private UIElement BuildInstanceDetailsPage(MinecraftInstance instance)
    {
        var isCurrent = string.Equals(_services.InstanceCatalog.GetCurrentInstanceKey(), instance.Key, StringComparison.OrdinalIgnoreCase);
        var content = new Grid { Margin = new Thickness(32, 24, 32, 0) };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var back = ActionButton("← 返回实例", "SecondaryButton", async (_, _) =>
        {
            _currentPage = LauncherPage.Instances;
            _instanceDetailKey = null;
            _instanceDetailTabIndex = 0;
            _downloadTasksReturnState = null;
            SetPageHeading(LauncherPage.Instances);
            SetSelectedNavigation(LauncherPage.Instances);
            PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
        });
        header.Children.Add(back);
        var titleStack = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var titleLine = new StackPanel { Orientation = Orientation.Horizontal };
        titleLine.Children.Add(instance.IsBroken || instance.MinecraftVersion is null
            ? new Border { Width = 42, Height = 42, Background = (Brush)FindResource("BrushCream200"), CornerRadius = (CornerRadius)FindResource("RadiusMedium"), Child = PixelMark(26) }
            : InstanceIconAssets.CreateForInstance(instance, _services.InstanceCatalog.GetIcon(instance), 42));
        titleLine.Children.Add(new Border { Width = 10 });
        titleLine.Children.Add(TextSingle(_services.InstanceCatalog.GetDisplayName(instance), 20, FontWeights.SemiBold, "BrushTextPrimary"));
        if (isCurrent) titleLine.Children.Add(Badge("当前实例", "BrushOrange200", "BrushOrange700", new Thickness(8, 0, 0, 0)));
        titleStack.Children.Add(titleLine);
        titleStack.Children.Add(TextSingle($"Minecraft {instance.MinecraftVersion ?? "未知"} · {instance.LoaderDisplay}", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);
        var isRunning = _services.GameLauncher.IsInstanceRunning(instance.Key);
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (isRunning)
        {
            headerActions.Children.Add(ActionButton("查看日志", "SecondaryButton", async (_, _) => await OpenGameLaunchPageAsync(_services.GameLauncher.GetLatestSession(instance.Key), instance), new Thickness(0, 0, 8, 0)));
            headerActions.Children.Add(ActionButton("终止", "DangerButton", (_, _) =>
            {
                if (_services.GameLauncher.GetLatestSession(instance.Key)?.Stop() == true) ShowToast("已发送停止信号", BannerTone.Warning);
            }));
        }
        else
        {
            var launch = ActionButton("启动", "PrimaryButton", async (_, _) => await StartLaunchInstanceAsync(instance));
            launch.IsEnabled = !instance.IsBroken;
            headerActions.Children.Add(launch);
        }
        Grid.SetColumn(headerActions, 2);
        header.Children.Add(headerActions);
        content.Children.Add(header);

        var tabs = new TabControl { Style = (Style)FindResource("ChocoTabControl") };
        var overview = new TabItem { Header = "概览" };
        var overviewStack = new StackPanel { Margin = new Thickness(0, 0, 12, 32) };
        overviewStack.Children.Add(Card(new StackPanel
        {
            Children =
            {
                TextSingle("实例信息", 16, FontWeights.SemiBold, "BrushTextPrimary"),
                TextMulti(instance.IsBroken ? instance.Error ?? "版本文件无法读取" : "版本文件已识别，可以继续调整 Choco 的单实例设置。", 13, FontWeights.Normal, instance.IsBroken ? "BrushDanger" : "BrushTextSecondary", new Thickness(0, 8, 0, 0)),
                TextSingle($"实例路径：{instance.Path}", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 12, 0, 0))
            }
        }, new Thickness(20), new Thickness(0, 0, 0, 12)));
        var description = _services.InstanceCatalog.GetDescription(instance);
        if (!string.IsNullOrWhiteSpace(description))
        {
            overviewStack.Children.Add(InfoCard("描述", description!, "BrushCream200"));
        }
        var infoGrid = new Grid();
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoGrid.Children.Add(StatCard("Minecraft 版本", instance.MinecraftVersion ?? "未知", "BrushOrange100", new Thickness(0, 12, 6, 0)));
        var loaderCard = StatCard("加载器", instance.LoaderDisplay, "BrushCream200", new Thickness(6, 12, 0, 0));
        Grid.SetColumn(loaderCard, 1);
        infoGrid.Children.Add(loaderCard);
        overviewStack.Children.Add(infoGrid);
        overviewStack.Children.Add(BuildQuickActionsCard(instance));
        overview.Content = ScrollFactories.ChocoPage(overviewStack);
        tabs.Items.Add(overview);

        var settings = new TabItem { Header = "设置" };
        settings.Content = ScrollFactories.ChocoPage(BuildInstanceSettingsPanel(instance));
        tabs.Items.Add(settings);

        var resources = new TabItem { Header = "资源管理" };
        resources.Content = BuildInstanceResourcesPanel(instance);
        tabs.Items.Add(resources);

        tabs.SelectionChanged += (_, _) => _instanceDetailTabIndex = tabs.SelectedIndex;
        if (_instanceDetailTabIndex is >= 0 and < 3) tabs.SelectedIndex = _instanceDetailTabIndex;
        Grid.SetRow(tabs, 1);
        content.Children.Add(tabs);
        return content;
    }

    private UIElement BuildQuickActionsCard(MinecraftInstance instance)
    {
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        AddQuickAction(actions, instance, "打开实例文件夹", InstanceFolderKind.InstanceRoot, ChocoIcons.Folder);

        var copy = QuickActionButton("复制实例路径", ChocoIcons.CopyPath, "复制实例路径", true);
        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(instance.Path);
                ShowToast("实例路径已复制");
            }
            catch (Exception exception)
            {
                ShowChocoMessage("无法复制实例路径", exception.Message);
            }
        };
        actions.Children.Add(copy);

        AddQuickAction(actions, instance, "打开存档", InstanceFolderKind.Saves, ChocoIcons.WorldSaves);
        AddQuickAction(actions, instance, "打开 Mod", InstanceFolderKind.Mods, ChocoIcons.ModsModules);
        AddQuickAction(actions, instance, "打开资源包", InstanceFolderKind.ResourcePacks, ChocoIcons.ResourceImage);
        AddQuickAction(actions, instance, "打开光影包", InstanceFolderKind.ShaderPacks, ChocoIcons.ShaderSun);
        AddQuickAction(actions, instance, "打开配置", InstanceFolderKind.Config, ChocoIcons.ConfigSliders);
        AddQuickAction(actions, instance, "打开日志", InstanceFolderKind.Logs, ChocoIcons.LogDocument);
        AddQuickAction(actions, instance, "打开投影", InstanceFolderKind.Schematics, ChocoIcons.SchematicsLayers, "打开 schematics 文件夹");
        AddQuickAction(actions, instance, "打开截图", InstanceFolderKind.Screenshots, ChocoIcons.ScreenshotCamera);
        var exportScript = QuickActionButton("导出启动脚本", ChocoIcons.TerminalScript, "导出 HMCL 兼容的 .ps1 / .bat 启动脚本", !instance.IsBroken);
        exportScript.Click += async (_, _) => await ExportInstanceLaunchScriptAsync(instance);
        actions.Children.Add(exportScript);

        return Card(new StackPanel
        {
            Children =
            {
                TextSingle("快捷操作", 16, FontWeights.SemiBold, "BrushTextPrimary"),
                TextSingle("常用文件夹与路径", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 12)),
                actions
            }
        }, new Thickness(20), new Thickness(0, 12, 0, 12));
    }

    private void AddQuickAction(WrapPanel panel, MinecraftInstance instance, string label, InstanceFolderKind kind, string geometry, string? tooltip = null)
    {
        var path = _services.InstanceCatalog.ResolveInstanceFolder(instance, kind);
        var enabled = path is not null;
        var shared = kind != InstanceFolderKind.InstanceRoot && _services.InstanceCatalog.GetSettings(instance).VersionIsolation == InheritChoice.Off;
        var button = QuickActionButton(label, geometry, enabled ? tooltip ?? (shared ? $"{label}（共享目录）" : label) : "实例文件夹不存在", enabled);
        button.Tag = kind;
        button.Click += (_, _) => OpenInstanceFolder(instance, kind);
        panel.Children.Add(button);
    }

    private Button QuickActionButton(string label, string geometry, string tooltip, bool enabled)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var icon = ChocoIcons.Create(geometry, size: 17, strokeThickness: 1.65);
        var text = Type.ForSize(label, 13, FontWeights.Medium, margin: new Thickness(8, 0, 0, 0));
        text.TextWrapping = TextWrapping.NoWrap;
        text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        content.Children.Add(icon);
        content.Children.Add(text);
        return new Button
        {
            Content = content,
            Style = (Style)FindResource("QuickActionButton"),
            ToolTip = tooltip,
            IsEnabled = enabled,
            Margin = new Thickness(0, 0, 8, 8)
        };
    }

    private void OpenInstanceFolder(MinecraftInstance instance, InstanceFolderKind kind)
    {
        var path = _services.InstanceCatalog.ResolveInstanceFolder(instance, kind);
        if (path is null)
        {
            ShowToast("实例文件夹不存在");
            return;
        }

        try
        {
            if (kind != InstanceFolderKind.InstanceRoot && !Directory.Exists(path))
                Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            ShowToast($"无法创建文件夹：{exception.Message}");
        }
    }

    private UIElement BuildInstanceSettingsPanel(MinecraftInstance instance)
    {
        var existing = _services.InstanceCatalog.GetSettings(instance);
        var stack = new StackPanel { Margin = new Thickness(0, 0, 12, 32) };
        var status = TextSingle("已自动保存", 12, FontWeights.SemiBold, "BrushSuccess");
        var statusBar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusBar.Children.Add(TextMulti("这些设置只对当前实例生效，不会影响其他实例。", 13, FontWeights.Normal, "BrushTextSecondary"));
        Grid.SetColumn(status, 1);
        statusBar.Children.Add(status);
        stack.Children.Add(Card(statusBar, new Thickness(12), new Thickness(0, 0, 0, 12)));

        var nameInput = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = _services.InstanceCatalog.GetDisplayName(instance), Tag = "输入实例显示名称", MaxLength = 40 };
        var descriptionInput = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = _services.InstanceCatalog.GetDescription(instance) ?? string.Empty, Tag = "输入实例备注或说明（可选）", MaxLength = 200, Height = 72, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 6, 0, 0) };
        var favoriteInput = new CheckBox { Content = "收藏此实例", IsChecked = _services.InstanceCatalog.IsFavorite(instance), Foreground = (Brush)FindResource("BrushTextPrimary"), Margin = new Thickness(0, 10, 0, 0) };
        var basic = new StackPanel();
        basic.Children.Add(TextSingle("基本信息", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        basic.Children.Add(TextSingle("显示名称", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 12, 0, 4)));
        basic.Children.Add(nameInput);
        basic.Children.Add(TextSingle("描述", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 10, 0, 0)));
        basic.Children.Add(descriptionInput);
        basic.Children.Add(favoriteInput);
        basic.Children.Add(TextSingle($"版本文件夹：{instance.VersionFolderName}", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 12, 0, 0)));
        basic.Children.Add(TextSingle($"实例路径：{instance.Path}", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 0)));
        stack.Children.Add(Card(basic, new Thickness(20), new Thickness(0, 0, 0, 12)));

        var isolation = new ComboBox { ItemsSource = SettingOptions.Inherit, ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"), SelectedValuePath = "Value", SelectedValue = existing.VersionIsolation, Style = (Style)FindResource("ChocoComboBox"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 220 };
        var windowTitle = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.WindowTitle ?? string.Empty, MaxLength = 100, Tag = "例如：Minecraft 1.21.1（可选）", Margin = new Thickness(0, 6, 0, 0) };
        var customInfo = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.CustomInfo ?? string.Empty, MaxLength = 200, Tag = "例如：Choco 启动器（可选）", Margin = new Thickness(0, 6, 0, 0) };
        var launchMetaGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        launchMetaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        launchMetaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        launchMetaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var windowTitleCol = new StackPanel();
        windowTitleCol.Children.Add(TextSingle("窗口标题（可选）", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        windowTitleCol.Children.Add(windowTitle);
        launchMetaGrid.Children.Add(windowTitleCol);
        var customInfoCol = new StackPanel();
        customInfoCol.Children.Add(TextSingle("自定义信息（可选）", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        customInfoCol.Children.Add(customInfo);
        Grid.SetColumn(customInfoCol, 2);
        launchMetaGrid.Children.Add(customInfoCol);

        var launchCard = new StackPanel();
        launchCard.Children.Add(TextSingle("启动选项", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        launchCard.Children.Add(TextSingle("版本隔离", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 10, 0, 0)));
        launchCard.Children.Add(isolation);
        launchCard.Children.Add(launchMetaGrid);
        stack.Children.Add(Card(launchCard, new Thickness(20), new Thickness(0, 0, 0, 12)));

        var preference = existing.JavaPreference ?? existing.JavaMode switch
        {
            JavaMode.VersionRange => new JavaPreferenceAuto(existing.JavaVersionRange),
            JavaMode.InstanceBundled => new JavaPreferenceRelative("jre\\bin\\java.exe"),
            JavaMode.CustomPath when !string.IsNullOrWhiteSpace(existing.JavaPath) => new JavaPreferenceExist(existing.JavaPath),
            _ => new JavaPreferenceGlobal()
        };
        var availableJava = _services.JavaManager.Entries.Where(entry => entry.IsEnabled && entry.Installation.IsStillAvailable).ToArray();
        var javaOptions = availableJava.Length == 0
            ? new List<SettingOption<JavaPreference>> { new("没有可用 Java，请先扫描或添加", preference) }
            : new List<SettingOption<JavaPreference>>
        {
            new("跟随全局设置", new JavaPreferenceGlobal()),
            new("自动选择合适的 Java", new JavaPreferenceAuto(existing.JavaVersionRange)),
            new("启动器目录下的 Java", new JavaPreferenceRelative("jre\\bin\\java.exe"))
        };
        javaOptions.AddRange(availableJava
            .Select(entry => new SettingOption<JavaPreference>(entry.ToString(), new JavaPreferenceExist(entry.Installation.JavaExePath))));
        var javaMode = new ComboBox { ItemsSource = javaOptions, ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"), SelectedValuePath = "Value", Style = (Style)FindResource("ChocoComboBox"), Margin = new Thickness(0, 6, 0, 0), MaxDropDownHeight = 240, IsEnabled = availableJava.Length > 0, ToolTip = availableJava.Length > 0 ? null : "没有可用 Java，请先到 设置 → Java 扫描或添加" };
        javaMode.SelectedItem = javaOptions.FirstOrDefault(option => option.Value.GetType() == preference.GetType()
            && (option.Value is JavaPreferenceExist exist && preference is JavaPreferenceExist current ? string.Equals(exist.Path, current.Path, StringComparison.OrdinalIgnoreCase) : true)) ?? javaOptions[0];
        var javaRange = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = preference is JavaPreferenceAuto auto ? auto.VersionRange ?? string.Empty : existing.JavaVersionRange ?? string.Empty, Tag = "例如 [17,25)", Margin = new Thickness(0, 6, 0, 0) };
        var memoryMode = new ComboBox { ItemsSource = SettingOptions.Memory, ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"), SelectedValuePath = "Value", SelectedValue = existing.MemoryMode, Style = (Style)FindResource("ChocoComboBox"), Margin = new Thickness(0, 6, 0, 0) };
        var memory = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = (existing.MemoryMb ?? 4096).ToString(), Tag = "1024–32768", Margin = new Thickness(0, 6, 0, 0) };
        var optimization = new ComboBox { ItemsSource = SettingOptions.Inherit, ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"), SelectedValuePath = "Value", SelectedValue = existing.MemoryOptimization, Style = (Style)FindResource("ChocoComboBox"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 220 };

        var javaGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        javaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        javaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        javaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var javaModeCol = new StackPanel();
        javaModeCol.Children.Add(TextSingle("Java 选择", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        javaModeCol.Children.Add(javaMode);
        javaGrid.Children.Add(javaModeCol);
        var javaRangeCol = new StackPanel();
        javaRangeCol.Children.Add(TextSingle("版本范围（自动模式）", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        javaRangeCol.Children.Add(javaRange);
        Grid.SetColumn(javaRangeCol, 2);
        javaGrid.Children.Add(javaRangeCol);

        var memGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        memGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        memGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        memGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        var memModeCol = new StackPanel();
        memModeCol.Children.Add(TextSingle("内存模式", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        memModeCol.Children.Add(memoryMode);
        memGrid.Children.Add(memModeCol);
        var memSizeCol = new StackPanel();
        memSizeCol.Children.Add(TextSingle("分配内存（MB）", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        memSizeCol.Children.Add(memory);
        Grid.SetColumn(memSizeCol, 2);
        memGrid.Children.Add(memSizeCol);

        var runtime = new StackPanel();
        runtime.Children.Add(TextSingle("Java 与内存", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        runtime.Children.Add(javaGrid);
        runtime.Children.Add(memGrid);
        var autoMemMb = Services.Launch.HmclSystemMemory.GetAutoAllocatedMemoryMb(is32BitJava: false);
        var memHint = TextSingle(string.Empty, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0));
        runtime.Children.Add(memHint);
        void SyncRuntimeInputStates()
        {
            var isAutoJava = javaMode.SelectedValue is JavaPreferenceAuto;
            javaRange.IsEnabled = isAutoJava;
            javaRange.ToolTip = isAutoJava ? "例如 [17,25)" : "仅在选择「自动选择合适的 Java」时生效";
            var memMode = memoryMode.SelectedValue is MemoryMode mm ? mm : MemoryMode.Inherit;
            var isCustomMemory = memMode == MemoryMode.Custom;
            memory.IsEnabled = isCustomMemory;
            memory.ToolTip = isCustomMemory ? "手动指定最大分配内存（MB）" : "自动模式下由启动器根据可用物理内存计算";
            var launcherSettings = _services.Settings.Launcher;
            memHint.Text = memMode switch
            {
                MemoryMode.Custom => "已开启手动内存：将按上方 MB 值设置 -Xmx",
                MemoryMode.Auto => $"当前实例强制自动分配约 {autoMemMb} MB（根据可用物理内存计算）",
                _ when launcherSettings.DefaultMemoryMode == MemoryMode.Custom => $"跟随全局启动器设置：当前默认手动分配 {launcherSettings.DefaultMemoryMb} MB",
                _ => $"跟随全局启动器设置：当前自动分配约 {autoMemMb} MB（根据可用物理内存计算）"
            };
        }
        SyncRuntimeInputStates();
        javaMode.SelectionChanged += (_, _) => SyncRuntimeInputStates();
        memoryMode.SelectionChanged += (_, _) => SyncRuntimeInputStates();
        runtime.Children.Add(TextSingle("内存优化", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 10, 0, 0)));
        runtime.Children.Add(optimization);
        stack.Children.Add(Card(runtime, new Thickness(20), new Thickness(0, 0, 0, 12)));

        var account = new StackPanel();
        account.Children.Add(TextSingle("账户与服务器", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        var activeAcc = _services.Accounts.ActiveAccount;
        var accRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        accRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        accRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        accRow.Children.Add(TextSingle(activeAcc is null ? "尚未选择账户 · 启动时可快速输入离线玩家名" : activeAcc.Kind == AccountKind.Microsoft ? $"当前 Microsoft 正版账户：{activeAcc.Username}" : $"当前离线账户：{activeAcc.Username}", 13, FontWeights.Normal, "BrushTextSecondary"));
        var manageAcc = ActionButton("管理账户", "SecondaryButton", async (_, _) => await NavigateAsync(LauncherPage.Accounts), new Thickness(8, 0, 0, 0));
        Grid.SetColumn(manageAcc, 1);
        accRow.Children.Add(manageAcc);
        account.Children.Add(accRow);
        account.Children.Add(TextSingle("自动进入服务器（可选）", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 10, 0, 0)));
        var server = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.AutoJoinServer ?? string.Empty, Tag = "host 或 host:port", Margin = new Thickness(0, 6, 0, 0) };
        account.Children.Add(server);
        stack.Children.Add(Card(account, new Thickness(20), new Thickness(0, 0, 0, 12)));

        var jvm = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.JvmArgs ?? string.Empty, Tag = "附加 JVM 参数（如 -XX:+UseG1GC）", Height = 68, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 6, 0, 0) };
        var gameArgs = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.GameArgs ?? string.Empty, Tag = "附加游戏参数", Height = 68, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 6, 0, 0) };
        var gc = new ComboBox { ItemsSource = SettingOptions.Gc, ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"), SelectedValuePath = "Value", SelectedValue = existing.GcMode, Style = (Style)FindResource("ChocoComboBox"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 220 };
        var preLaunch = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = existing.PreLaunchCommand ?? string.Empty, Tag = "启动前命令只保存，不会执行", Margin = new Thickness(0, 6, 0, 0) };
        var wait = new CheckBox { Content = "等待命令执行完成后再继续启动（仅保留配置）", IsChecked = existing.WaitForPreLaunch, IsEnabled = false, ToolTip = "当前安全策略不执行启动前命令，此项仅保留配置", Foreground = (Brush)FindResource("BrushTextPrimary"), Margin = new Thickness(0, 10, 0, 0) };
        var modUpdate = new CheckBox { Content = "禁止更新 Mod（仅保留配置）", IsChecked = existing.DisableModUpdate, IsEnabled = false, ToolTip = "尚未接入自动 Mod 更新，此项仅保留配置", Foreground = (Brush)FindResource("BrushTextPrimary"), Tag = "mod", Margin = new Thickness(0, 8, 0, 0) };
        var fileCheck = new CheckBox { Content = "关闭文件校验", IsChecked = existing.SkipFileCheck, Foreground = (Brush)FindResource("BrushTextPrimary"), Tag = "file", Margin = new Thickness(0, 8, 0, 0) };
        var wrapper = new CheckBox { Content = "禁用 Java Launch Wrapper（仅保留配置）", IsChecked = existing.DisableJavaLaunchWrapper, IsEnabled = false, ToolTip = "由 HMCL 启动核心按版本清单自动管理 LaunchWrapper，此项仅保留配置", Foreground = (Brush)FindResource("BrushTextPrimary"), Tag = "wrapper", Margin = new Thickness(0, 8, 0, 0) };
        var lwjgl = new CheckBox { Content = "禁用 LWJGL Unsafe Agent", IsChecked = existing.DisableLwjglUnsafeAgent, Foreground = (Brush)FindResource("BrushTextPrimary"), Tag = "lwjgl", Margin = new Thickness(0, 8, 0, 0) };
        var width = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Width = 120, Text = (existing.ResolutionWidth ?? 854).ToString(), Tag = "宽度" };
        var height = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Width = 120, Text = (existing.ResolutionHeight ?? 480).ToString(), Tag = "高度" };
        var fullscreen = new CheckBox { Content = "全屏启动", IsChecked = existing.Fullscreen, Foreground = (Brush)FindResource("BrushTextPrimary"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        var resolution = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        resolution.Children.Add(width);
        resolution.Children.Add(TextSingle("×", 14, FontWeights.Medium, "BrushTextSecondary", new Thickness(8, 0, 8, 0)));
        resolution.Children.Add(height);
        resolution.Children.Add(fullscreen);
        var advanced = new StackPanel();
        advanced.Children.Add(TextSingle("高级选项", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        advanced.Children.Add(TextMulti("不正确的参数可能导致游戏无法启动。不确定时请保持默认值。", 12, FontWeights.Normal, "BrushWarning", new Thickness(0, 8, 0, 8)));
        advanced.Children.Add(TextSingle("Java 虚拟机参数", 12, FontWeights.SemiBold, "BrushTextSecondary"));
        advanced.Children.Add(jvm);
        advanced.Children.Add(TextSingle("游戏参数", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        advanced.Children.Add(gameArgs);
        advanced.Children.Add(TextSingle("内存管理 / GC", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        advanced.Children.Add(gc);
        advanced.Children.Add(TextSingle("启动前执行命令", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        advanced.Children.Add(preLaunch);
        advanced.Children.Add(wait);
        advanced.Children.Add(modUpdate);
        advanced.Children.Add(fileCheck);
        advanced.Children.Add(wrapper);
        advanced.Children.Add(lwjgl);
        advanced.Children.Add(TextSingle("分辨率", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        advanced.Children.Add(resolution);
        stack.Children.Add(new Expander { Header = "展开高级参数", Content = advanced, IsExpanded = false, Foreground = (Brush)FindResource("BrushTextPrimary"), Margin = new Thickness(0, 0, 0, 12) });


        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        async Task SaveCurrentSettings()
        {
            timer.Stop();
            status.Text = "保存中…";
            try
            {
                var updated = _services.InstanceCatalog.GetSettings(instance);
                updated.WindowTitle = string.IsNullOrWhiteSpace(windowTitle.Text) ? null : windowTitle.Text.Trim();
                updated.CustomInfo = string.IsNullOrWhiteSpace(customInfo.Text) ? null : customInfo.Text.Trim();
                updated.VersionIsolation = isolation.SelectedValue is InheritChoice iso ? iso : InheritChoice.Inherit;
                var selectedPreference = javaMode.SelectedValue as JavaPreference ?? new JavaPreferenceGlobal();
                updated.JavaPreference = selectedPreference switch
                {
                    JavaPreferenceAuto => new JavaPreferenceAuto(string.IsNullOrWhiteSpace(javaRange.Text) ? null : javaRange.Text.Trim()),
                    JavaPreferenceExist exist => new JavaPreferenceExist(exist.Path),
                    JavaPreferenceRelative relative => new JavaPreferenceRelative(relative.RelativePath),
                    _ => new JavaPreferenceGlobal()
                };
                updated.JavaMode = selectedPreference switch
                {
                    JavaPreferenceAuto => JavaMode.Auto,
                    JavaPreferenceExist => JavaMode.CustomPath,
                    JavaPreferenceRelative => JavaMode.InstanceBundled,
                    _ => JavaMode.Auto
                };
                updated.JavaVersionRange = updated.JavaPreference is JavaPreferenceAuto autoPreference ? autoPreference.VersionRange : null;
                updated.JavaPath = updated.JavaPreference is JavaPreferenceExist existPreference ? existPreference.Path : null;
                updated.MemoryMode = memoryMode.SelectedValue is MemoryMode mm ? mm : MemoryMode.Inherit;
                updated.MemoryMb = int.TryParse(memory.Text.Trim(), out var mb) && mb is >= 1024 and <= 32768 ? mb : null;
                updated.MemoryOptimization = optimization.SelectedValue is InheritChoice mo ? mo : InheritChoice.Inherit;
                updated.AutoJoinServer = string.IsNullOrWhiteSpace(server.Text) ? null : server.Text.Trim();
                updated.JvmArgs = string.IsNullOrWhiteSpace(jvm.Text) ? null : jvm.Text.Trim();
                updated.GameArgs = string.IsNullOrWhiteSpace(gameArgs.Text) ? null : gameArgs.Text.Trim();
                updated.GcMode = gc.SelectedValue is GcMode gcMode ? gcMode : GcMode.Inherit;
                updated.PreLaunchCommand = string.IsNullOrWhiteSpace(preLaunch.Text) ? null : preLaunch.Text.Trim();
                updated.WaitForPreLaunch = wait.IsChecked == true;
                updated.DisableModUpdate = modUpdate.IsChecked == true;
                updated.SkipFileCheck = fileCheck.IsChecked == true;
                updated.DisableJavaLaunchWrapper = wrapper.IsChecked == true;
                updated.DisableLwjglUnsafeAgent = lwjgl.IsChecked == true;
                updated.ResolutionWidth = int.TryParse(width.Text.Trim(), out var w) && w is >= 320 and <= 7680 ? w : null;
                updated.ResolutionHeight = int.TryParse(height.Text.Trim(), out var h) && h is >= 240 and <= 7680 ? h : null;
                updated.Fullscreen = fullscreen.IsChecked == true;
                await _services.InstanceCatalog.SaveMetadataAsync(instance, nameInput.Text, descriptionInput.Text, favoriteInput.IsChecked == true);
                await _services.InstanceCatalog.SaveSettingsAsync(instance, updated);
                status.Text = "已自动保存";
                status.Foreground = (Brush)FindResource("BrushSuccess");
            }
            catch (Exception exception)
            {
                status.Text = "保存失败";
                status.Foreground = (Brush)FindResource("BrushDanger");
                ShowToast($"设置保存失败：{exception.Message}");
            }
        }
        void ScheduleSave()
        {
            status.Text = "待保存…";
            status.Foreground = (Brush)FindResource("BrushWarning");
            timer.Stop();
            timer.Start();
        }
        timer.Tick += async (_, _) => await SaveCurrentSettings();
        foreach (var input in new[] { nameInput, descriptionInput, windowTitle, customInfo, javaRange, memory, server, jvm, gameArgs, preLaunch, width, height }) input.TextChanged += (_, _) => ScheduleSave();
        foreach (var check in new[] { favoriteInput, wait, modUpdate, fileCheck, wrapper, lwjgl, fullscreen }) { check.Checked += (_, _) => ScheduleSave(); check.Unchecked += (_, _) => ScheduleSave(); }
        foreach (var combo in new[] { isolation, javaMode, memoryMode, optimization, gc }) combo.SelectionChanged += (_, _) => ScheduleSave();
        return stack;
    }

    private async Task AddGameFoldersFromDialogAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "添加游戏文件夹",
            Multiselect = true,
            ValidateNames = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var added = await _services.InstanceCatalog.AddFoldersAsync(dialog.FolderNames);
            var refreshed = await _services.InstanceCatalog.RefreshAsync();
            PageHost.Content = BuildInstanceLibraryPage(refreshed);
            ShowToast(added == 0 ? "没有添加新的游戏文件夹" : $"已添加 {added} 个游戏文件夹");
        }
        catch (Exception exception)
        {
            ShowChocoMessage("无法添加游戏文件夹", exception.Message);
        }
    }

    private async Task OpenInstanceDetailsAsync(MinecraftInstance instance)
    {
        _currentPage = LauncherPage.InstanceDetails;
        _instanceDetailKey = instance.Key;
        _instanceDetailTabIndex = 0;
        SetSelectedNavigation(LauncherPage.InstanceDetails);
        PageTitle.Text = "实例详情";
        PageSubtitle.Text = "查看概览并调整当前实例的独立设置";
        try
        {
            await _services.InstanceCatalog.SetCurrentInstanceAsync(instance);
        }
        catch (Exception exception)
        {
            ShowToast($"当前实例未能写入磁盘：{exception.Message}");
        }
        PageHost.Content = BuildInstanceDetailsPage(instance);
    }

    private static void OpenInExplorer(string path)
    {
        if (!Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private async Task DeleteInstanceFromMenuAsync(MinecraftInstance instance, bool skipConfirmation)
    {
        if (_services.GameLauncher.IsInstanceRunning(instance.Key))
        {
            ShowChocoMessage("实例正在运行", "该实例当前正在启动或运行中，请先退出或终止游戏进程后再删除。");
            return;
        }
        var exists = Directory.Exists(instance.Path);
        if (!skipConfirmation)
        {
            var confirmed = exists
                ? ShowDeleteConfirm(instance)
                : ShowChocoConfirm("从实例库移除", $"实例文件夹不存在，是否只移除“{_services.InstanceCatalog.GetDisplayName(instance)}”的实例库记录？磁盘文件不会被操作。");
            if (!confirmed) return;
        }

        try
        {
            var previousKey = _services.InstanceCatalog.GetCurrentInstanceKey();
            await _services.InstanceCatalog.DeleteInstanceAsync(instance);
            var refreshed = await _services.InstanceCatalog.RefreshAsync();
            var current = await _services.InstanceCatalog.EnsureCurrentInstanceAsync(refreshed);
            var deletedCurrent = string.Equals(previousKey, instance.Key, StringComparison.OrdinalIgnoreCase);
            _currentPage = LauncherPage.Instances;
            _instanceDetailKey = null;
            _instanceDetailTabIndex = 0;
            SetSelectedNavigation(LauncherPage.Instances);
            SetPageHeading(LauncherPage.Instances);
            PageHost.Content = BuildInstanceLibraryPage(refreshed);
            ShowToast(deletedCurrent
                ? current is null ? "当前实例已删除" : $"当前实例已删除，已切换到「{_services.InstanceCatalog.GetDisplayName(current)}」"
                : exists ? "实例已移到回收站" : "实例已从实例库移除");
        }
        catch (Exception exception)
        {
            ShowChocoMessage("无法删除实例", exception.Message);
        }
    }

}
