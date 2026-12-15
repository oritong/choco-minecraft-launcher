using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private UIElement BuildLauncherSettingsSection()
    {
        var content = NewPageContent();
        var current = _services.Settings.Launcher.Clone();
        current.Normalize();

        var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.Children.Add(TextSingle("启动器", 24, FontWeights.SemiBold, "BrushTextPrimary"));

        var status = TextSingle("已自动保存", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 12, 0));
        status.VerticalAlignment = VerticalAlignment.Center;
        var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerRight.Children.Add(status);
        var reset = ActionButton("恢复默认", "SecondaryButton", async (_, _) =>
        {
            var defaults = LauncherRuntimeSettings.Defaults();
            await SaveLauncherSettingsAsync(defaults, status);
            _services.DownloadQueue.SetMaxConcurrency(defaults.MaxConcurrentDownloads);
            PageHost.Content = BuildSettingsPage();
            ShowToast("启动器设置已恢复默认");
        });
        AutomationProperties.SetName(reset, "恢复启动器默认设置");
        headerRight.Children.Add(reset);
        Grid.SetColumn(headerRight, 1);
        heading.Children.Add(headerRight);
        content.Children.Add(heading);

        var isolationOptions = new SettingOption<InheritChoice>[]
        {
            new("开启（每个实例独立存档、Mod 与配置）", InheritChoice.On),
            new("关闭（同一游戏目录共享版本根目录）", InheritChoice.Off)
        };
        var memoryOptions = new SettingOption<MemoryMode>[]
        {
            new("自动配置（根据物理内存计算）", MemoryMode.Auto),
            new("手动指定默认上限", MemoryMode.Custom)
        };
        var afterLaunchOptions = new SettingOption<AfterLaunchBehavior>[]
        {
            new("打开启动日志页", AfterLaunchBehavior.OpenLaunchLog),
            new("最小化启动器窗口", AfterLaunchBehavior.MinimizeLauncher),
            new("保持当前页面", AfterLaunchBehavior.KeepWindow)
        };
        var concurrencyOptions = new SettingOption<int>[]
        {
            new("1 个任务（最节省带宽）", 1),
            new("2 个任务", 2),
            new("3 个任务", 3),
            new("4 个任务（推荐）", 4),
            new("6 个任务", 6),
            new("8 个任务", 8)
        };

        var defaultsRows = new StackPanel();
        defaultsRows.Children.Add(DownloadPreferenceRow(
            "默认版本隔离",
            "新建或设置为「跟随全局」的实例将遵循此规则",
            isolationOptions,
            current.DefaultVersionIsolation,
            async value =>
            {
                current.DefaultVersionIsolation = value;
                await SaveLauncherSettingsAsync(current, status);
            }));

        defaultsRows.Children.Add(DownloadPreferenceRow(
            "默认内存模式",
            "实例未单独指定内存时使用的分配策略",
            memoryOptions,
            current.DefaultMemoryMode,
            async value =>
            {
                current.DefaultMemoryMode = value;
                await SaveLauncherSettingsAsync(current, status);
            }));

        var memoryBox = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Width = 120,
            Height = 40,
            Text = current.DefaultMemoryMb.ToString(),
            Tag = "1024-32768",
            ToolTip = "仅在「默认内存模式」设为手动指定时生效（1024-32768 MB）",
            IsEnabled = current.DefaultMemoryMode == MemoryMode.Custom
        };
        AutomationProperties.SetName(memoryBox, "默认分配内存 MB");
        var applyMemoryButton = ActionButton("应用", "SecondaryButton", async (_, _) =>
        {
            if (!int.TryParse(memoryBox.Text.Trim(), out var mb) || mb is < 1024 or > 32768)
            {
                ShowToast("默认内存应在 1024 到 32768 MB 之间", BannerTone.Warning);
                memoryBox.Text = current.DefaultMemoryMb.ToString();
                return;
            }
            current.DefaultMemoryMb = mb;
            await SaveLauncherSettingsAsync(current, status);
            ShowToast($"默认内存上限已设为 {mb} MB");
        }, new Thickness(8, 0, 0, 0));
        applyMemoryButton.Height = 40;
        applyMemoryButton.IsEnabled = current.DefaultMemoryMode == MemoryMode.Custom;

        var autoMemoryMb = Services.Launch.HmclSystemMemory.GetAutoAllocatedMemoryMb(is32BitJava: false);
        var memoryHint = TextMulti(
            current.DefaultMemoryMode == MemoryMode.Custom
                ? $"当前默认分配 {current.DefaultMemoryMb} MB（-Xmx）。"
                : $"当前自动模式下约分配 {autoMemoryMb} MB。",
            12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0));

        // Sync memory input enable state whenever the page rebuilds or mode switches
        if (defaultsRows.Children[1] is Grid modeGrid && modeGrid.Children.OfType<ComboBox>().FirstOrDefault() is { } modeCombo)
        {
            modeCombo.SelectionChanged += (_, _) =>
            {
                var custom = Equals(modeCombo.SelectedValue, MemoryMode.Custom);
                memoryBox.IsEnabled = custom;
                applyMemoryButton.IsEnabled = custom;
                memoryHint.Text = custom
                    ? $"当前默认分配 {current.DefaultMemoryMb} MB（-Xmx）。"
                    : $"当前自动模式下约分配 {autoMemoryMb} MB。";
            };
        }

        var memValueRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        memValueRow.Children.Add(memoryBox);
        memValueRow.Children.Add(TextSingle("MB", 13, FontWeights.Medium, "BrushTextSecondary", new Thickness(8, 0, 0, 0)));
        memValueRow.Children.Add(applyMemoryButton);
        defaultsRows.Children.Add(BuildCustomLauncherRow("默认手动内存上限", memoryHint, memValueRow));

        content.Children.Add(SectionHeading("启动与实例默认项", null, null, null, new Thickness(0, 0, 0, 12)));
        content.Children.Add(Card(defaultsRows, new Thickness(20), new Thickness(0, 0, 0, 16)));

        var behaviorRows = new StackPanel();
        behaviorRows.Children.Add(DownloadPreferenceRow(
            "启动游戏后",
            "启动实例后启动器窗口的响应方式",
            afterLaunchOptions,
            current.AfterLaunch,
            async value =>
            {
                current.AfterLaunch = value;
                await SaveLauncherSettingsAsync(current, status);
            }));

        behaviorRows.Children.Add(DownloadPreferenceRow(
            "最大同时下载任务数",
            "控制下载队列并行执行的安装与文件下载数量（1-8）",
            concurrencyOptions,
            current.MaxConcurrentDownloads,
            async value =>
            {
                current.MaxConcurrentDownloads = value;
                _services.DownloadQueue.SetMaxConcurrency(value);
                await SaveLauncherSettingsAsync(current, status);
                ShowToast($"最大同时下载数已调整为 {value}");
            }));

        var confirmExitCheck = new CheckBox
        {
            Style = (Style)FindResource("ChocoCheckBox"),
            IsChecked = current.ConfirmExitWithActiveWork,
            Content = TextMulti("关闭启动器时若有下载或游戏仍在运行则弹出确认", 14, FontWeights.Normal, "BrushTextPrimary"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetName(confirmExitCheck, "退出前确认未完成任务");
        confirmExitCheck.Checked += async (_, _) =>
        {
            current.ConfirmExitWithActiveWork = true;
            await SaveLauncherSettingsAsync(current, status);
        };
        confirmExitCheck.Unchecked += async (_, _) =>
        {
            current.ConfirmExitWithActiveWork = false;
            await SaveLauncherSettingsAsync(current, status);
        };
        behaviorRows.Children.Add(confirmExitCheck);

        content.Children.Add(SectionHeading("窗口与下载队列", null, null, null, new Thickness(0, 0, 0, 12)));
        content.Children.Add(Card(behaviorRows, new Thickness(20)));
        content.Children.Add(TextMulti("实例内单独指定的内存与版本隔离设置会覆盖这里的全局默认值。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(4, 8, 0, 0)));
        return content;
    }

    private UIElement BuildCustomLauncherRow(string title, TextBlock descriptionBlock, UIElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(TextMulti(title, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        label.Children.Add(descriptionBlock);
        grid.Children.Add(label);
        grid.SizeChanged += (_, _) =>
        {
            var compact = grid.ActualWidth < 600;
            Grid.SetColumnSpan(label, compact ? 3 : 1);
            Grid.SetRow(control, compact ? 1 : 0);
            Grid.SetColumn(control, compact ? 0 : 2);
            Grid.SetColumnSpan(control, compact ? 3 : 1);
            if (control is FrameworkElement element)
                element.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        };
        Grid.SetColumn(control, 2);
        grid.Children.Add(control);
        return grid;
    }

    private async Task SaveLauncherSettingsAsync(LauncherRuntimeSettings settings, TextBlock status)
    {
        try
        {
            status.Text = "保存中…";
            status.Foreground = (Brush)FindResource("BrushWarning");
            await _services.Settings.SaveLauncherAsync(settings);
            status.Text = "已自动保存";
            status.Foreground = (Brush)FindResource("BrushSuccess");
        }
        catch (Exception exception)
        {
            status.Text = "保存失败";
            status.Foreground = (Brush)FindResource("BrushDanger");
            ShowChocoMessage("设置保存失败", exception.Message);
        }
    }
}
