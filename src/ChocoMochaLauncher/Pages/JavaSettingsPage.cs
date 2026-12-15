using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services.Java;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private bool _javaInitialScanStarted;
    private bool _javaScanInProgress;
    private bool _javaScanSkeletonVisible;
    private SettingsSection _settingsSection = SettingsSection.General;
    private ScrollViewer? _settingsPageScrollViewer;
    private ContentControl? _settingsContentHost;

    private UIElement BuildJavaSettingsSection()
    {
        var content = NewPageContent();
        var entries = _services.JavaManager.Entries;
        var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.Children.Add(TextSingle("Java", 24, FontWeights.SemiBold, "BrushTextPrimary"));
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var scan = ActionButton(_javaScanInProgress ? "扫描中…" : "扫描", "SecondaryButton", async (_, _) => await ScanJavaSettingsAsync(), new Thickness(0));
        scan.IsEnabled = !_javaScanInProgress;
        actions.Children.Add(scan);
        actions.Children.Add(ActionButton("添加", "PrimaryButton", (_, _) => AddJavaSettings(), new Thickness(8, 0, 0, 0)));
        Grid.SetColumn(actions, 1);
        heading.Children.Add(actions);
        content.Children.Add(heading);

        var automatic = _services.JavaSelector.SelectAutomatic()?.Entry;
        var automaticSummary = TextSingle(automatic is null
            ? "自动选择：没有符合条件的 Java"
            : $"自动选择：{automatic.Installation.DisplayName} · {automatic.Installation.Brand}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0));
        automaticSummary.ToolTip = automatic?.Installation.DisplayDetail ?? "启用或添加 Java 后，Choco 会根据游戏版本自动匹配。";
        var summary = Card(new Grid
        {
            Children =
            {
                new StackPanel
                {
                    Children =
                    {
                        TextSingle($"已发现 {entries.Count} 个 Java · {entries.Count(entry => entry.IsEnabled)} 个已启用 · 全局：{(_services.JavaManager.SelectedPath is null ? "自动选择" : "已指定")}", 13, FontWeights.Normal, "BrushTextSecondary"),
                        automaticSummary
                    }
                }
            }
        }, new Thickness(20), new Thickness(0, 0, 0, 12));
        content.Children.Add(summary);
        var list = new StackPanel();
        if (_javaScanSkeletonVisible)
        {
            for (var index = 0; index < 3; index++) list.Children.Add(CreateSkeletonRow(64, new Thickness(0, 0, 0, 4)));
        }
        else
        {
            list.Children.Add(BuildJavaAutoRow(hasEntries: entries.Count > 0));
            for (var index = 0; index < entries.Count; index++)
            {
                list.Children.Add(BuildJavaEntryRow(entries[index], isLast: index == entries.Count - 1));
            }
            if (entries.Count == 0)
            {
                list.Children.Add(EmptyCard("还没有找到 Java", "请先安装一个 Java 运行时（推荐 Java 17 或 21），装好后点击扫描。", "扫描", async (_, _) => await ScanJavaSettingsAsync()));
                list.Children.Add(TextMulti("已检查注册表、PATH、Program Files、用户目录与各磁盘根目录。", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(12, 8, 12, 8)));
            }
        }
        content.Children.Add(Card(list, new Thickness(8, 8, 8, 8), new Thickness(0, 0, 0, 12)));
        content.Children.Add(TextMulti("Choco 不会修改系统 Java。禁用只会让它不参与自动选择。", 13, FontWeights.Normal, "BrushTextSecondary"));
        return content;
    }

    private Border BuildJavaAutoRow(bool hasEntries)
    {
        var isSelected = string.IsNullOrWhiteSpace(_services.JavaManager.SelectedPath);
        var candidate = _services.JavaSelector.SelectAutomatic()?.Entry;
        var details = candidate is null
            ? "当前没有可用候选 Java"
            : $"当前候选：{candidate.Installation.DisplayName} · {candidate.Installation.Brand} · {candidate.Installation.JavaFolder}";
        var copy = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                TextSingle("自动选择", 14, FontWeights.SemiBold, "BrushTextPrimary"),
                TextSingle(details, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 2, 0, 0))
            }
        };
        var radio = new RadioButton
        {
            Content = copy,
            IsChecked = isSelected,
            IsEnabled = true,
            VerticalContentAlignment = VerticalAlignment.Center,
            GroupName = "GlobalJava",
            Margin = new Thickness(13, 0, 0, 0),
            ToolTip = candidate?.Installation.DisplayDetail ?? details
        };
        radio.Checked += async (_, _) =>
        {
            await _services.JavaManager.SetSelectedAsync(null);
            ShowToast("已改为自动选择");
            RefreshJavaSettingsSection();
        };
        var layout = new Grid { Margin = new Thickness(0, 10, 12, 10) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var accent = new Border
        {
            Width = 3,
            Background = (Brush)FindResource("BrushOrange500"),
            CornerRadius = new CornerRadius(2),
            Opacity = isSelected ? 1 : 0,
            Margin = new Thickness(0, 2, 0, 2)
        };
        layout.Children.Add(accent);
        Grid.SetColumn(radio, 1);
        layout.Children.Add(radio);
        var row = new Border
        {
            MinHeight = 62,
            Background = isSelected ? (Brush)FindResource("BrushOrange100") : Brushes.Transparent,
            BorderBrush = (Brush)FindResource("BrushCream200"),
            BorderThickness = new Thickness(0, 0, 0, !isSelected && hasEntries ? 1 : 0),
            CornerRadius = isSelected ? new CornerRadius(10) : new CornerRadius(0),
            Focusable = true,
            Cursor = Cursors.Hand,
            Child = layout
        };
        row.MouseLeftButtonUp += (_, args) =>
        {
            if (args.Handled) return;
            radio.IsChecked = true;
            args.Handled = true;
        };
        row.PreviewKeyDown += (_, args) =>
        {
            if (args.Key is not Key.Enter and not Key.Space) return;
            radio.IsChecked = true;
            args.Handled = true;
        };
        return row;
    }

    private Border BuildJavaEntryRow(JavaEntry entry, bool isLast)
    {
        var selected = string.Equals(_services.JavaManager.SelectedPath, entry.Installation.JavaExePath, StringComparison.OrdinalIgnoreCase);
        var radio = new RadioButton
        {
            Content = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    TextSingle(entry.Installation.DisplayName, 14, FontWeights.SemiBold, "BrushTextPrimary"),
                    TextSingle($"{entry.Installation.Brand} · {entry.Installation.Version} · {(entry.Installation.Is64Bit ? "64 Bit" : "32 Bit")}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 2, 0, 0)),
                    TextSingle(entry.Installation.JavaFolder, 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 2, 0, 0))
                }
            },
            IsChecked = selected,
            IsEnabled = entry.IsEnabled && entry.Installation.IsStillAvailable,
            GroupName = "GlobalJava",
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(13, 0, 8, 0),
            ToolTip = entry.Installation.DisplayDetail
        };
        radio.Checked += async (_, _) =>
        {
            await _services.JavaManager.SetSelectedAsync(entry.Installation.JavaExePath);
            RefreshJavaSettingsSection();
        };
        var title = ((StackPanel)radio.Content).Children.OfType<TextBlock>().First();
        if (!entry.IsEnabled || !entry.Installation.IsStillAvailable) { title.TextDecorations = TextDecorations.Strikethrough; title.Foreground = (Brush)FindResource("BrushCocoa300"); }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var sourceBadge = entry.Source switch
        {
            JavaSource.ManualAdded => BadgeControls.Orange("手动添加"),
            JavaSource.AutoInstalled => BadgeControls.Neutral("自动安装"),
            _ => BadgeControls.Neutral("自动扫描")
        };
        sourceBadge.Margin = new Thickness(0, 0, 4, 0);
        actions.Children.Add(sourceBadge);
        if (selected)
        {
            var selectedBadge = BadgeControls.Success("使用中");
            selectedBadge.Margin = new Thickness(0, 0, 4, 0);
            actions.Children.Add(selectedBadge);
        }
        if (entry.Installation.IsStillAvailable)
        {
            actions.Children.Add(ChocoIconButton.Create(ChocoIcons.Create(ChocoIcons.Info, 16, 1.6), "Java 信息", (_, args) =>
            {
                args.Handled = true;
                ShowChocoMessage("Java 信息", $"类型：{(entry.Installation.IsJre ? "JRE" : "JDK")}\n版本：{entry.Installation.Version}\n架构：{entry.Installation.Architecture}（{(entry.Installation.Is64Bit ? "64 Bit" : "32 Bit")}）\n发行商：{entry.Installation.Brand}\n位置：{entry.Installation.JavaFolder}");
            }));
            actions.Children.Add(ChocoIconButton.Create(ChocoIcons.Create(ChocoIcons.Folder, 16, 1.6), "打开文件夹", (_, args) =>
            {
                args.Handled = true;
                Process.Start(new ProcessStartInfo("explorer.exe", entry.Installation.JavaFolder) { UseShellExecute = true });
            }));
            actions.Children.Add(ChocoIconButton.Create(ChocoIcons.Create(entry.IsEnabled ? ChocoIcons.Disable : ChocoIcons.Check, 16, 1.6), entry.IsEnabled ? "禁用此 Java" : "启用此 Java", async (_, args) =>
            {
                args.Handled = true;
                if (selected && entry.IsEnabled) { ShowToast("请先取消选择此 Java 作为默认 Java 后再禁用"); return; }
                if (entry.IsEnabled)
                {
                    await _services.InstanceCatalog.LoadAsync();
                    if (_services.InstanceCatalog.IsJavaSelectedByAnyInstance(entry.Installation.JavaExePath)) { ShowToast("请先为使用此 Java 的实例更换 Java 后再禁用"); return; }
                }
                await _services.JavaManager.SetEnabledAsync(entry, !entry.IsEnabled);
                RefreshJavaSettingsSection();
            }));
        }
        if (entry.Source is JavaSource.ManualAdded or JavaSource.AutoInstalled || !entry.Installation.IsStillAvailable)
            actions.Children.Add(ChocoIconButton.Create(ChocoIcons.Create(ChocoIcons.Close, 14, 1.6), "从列表移除", async (_, args) =>
            {
                args.Handled = true;
                await _services.JavaManager.RemoveAsync(entry);
                RefreshJavaSettingsSection();
            }));
        var grid = new Grid { Margin = new Thickness(0, 10, 12, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var accent = new Border
        {
            Width = 3,
            Background = (Brush)FindResource("BrushOrange500"),
            CornerRadius = new CornerRadius(2),
            Opacity = selected ? 1 : 0,
            Margin = new Thickness(0, 2, 0, 2)
        };
        grid.Children.Add(accent);
        Grid.SetColumn(radio, 1); grid.Children.Add(radio); Grid.SetColumn(actions, 2); grid.Children.Add(actions);
        var row = new Border
        {
            MinHeight = 76,
            Background = selected ? (Brush)FindResource("BrushOrange100") : Brushes.Transparent,
            BorderBrush = (Brush)FindResource("BrushCream200"),
            BorderThickness = new Thickness(0, 0, 0, !selected && !isLast ? 1 : 0),
            CornerRadius = selected ? new CornerRadius(10) : new CornerRadius(0),
            Focusable = true,
            Cursor = Cursors.Hand,
            ToolTip = entry.Installation.IsStillAvailable ? entry.Installation.DisplayDetail : "此 Java 不可用，请重新扫描",
            Child = grid,
            Opacity = !entry.IsEnabled || !entry.Installation.IsStillAvailable ? 0.58 : 1
        };
        row.MouseLeftButtonUp += (_, args) =>
        {
            if (args.Handled || !radio.IsEnabled) return;
            radio.IsChecked = true;
            args.Handled = true;
        };
        row.PreviewKeyDown += (_, args) =>
        {
            if (args.Key is not Key.Enter and not Key.Space || !radio.IsEnabled) return;
            radio.IsChecked = true;
            args.Handled = true;
        };
        return row;
    }

    private async Task ScanJavaSettingsAsync(bool showToast = true)
    {
        try
        {
            _javaScanInProgress = true;
            _javaScanSkeletonVisible = false;
            if (showToast) ShowToast("正在查找本机 Java…");
            var scanTask = _services.JavaManager.IsScanning
                ? WaitForExistingJavaScanAsync()
                : _services.JavaManager.ScanJavaAsync(true);
            var delayTask = Task.Delay(300);
            if (await Task.WhenAny(scanTask, delayTask) == delayTask && !scanTask.IsCompleted)
            {
                _javaScanSkeletonVisible = true;
                RefreshJavaSettingsSection();
            }
            var result = await scanTask;
            _javaScanInProgress = false;
            _javaScanSkeletonVisible = false;
            RefreshJavaSettingsSection();
            ShowToast($"已发现 {result.Found} 个 Java（新增 {result.Added} 个）");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _javaScanInProgress = false;
            _javaScanSkeletonVisible = false;
            RefreshJavaSettingsSection();
            ShowToast($"Java 扫描失败：{exception.Message}", BannerTone.Danger);
        }
    }

    private void RefreshJavaSettingsSection()
    {
        if (_currentPage != LauncherPage.Settings || _settingsSection != SettingsSection.Java) return;
        if (_settingsContentHost is not null)
        {
            _settingsContentHost.Content = BuildJavaSettingsSection();
            return;
        }
        PageHost.Content = BuildSettingsPage();
    }

    private async Task<JavaScanResult> WaitForExistingJavaScanAsync()
    {
        while (_services.JavaManager.IsScanning) await Task.Delay(100);
        return await _services.JavaManager.ScanJavaAsync(force: false);
    }

    private void AddJavaSettings()
    {
        var dialog = new OpenFileDialog { Title = "选择 Java 程序", Filter = "Java 程序 (java.exe)|java.exe", CheckFileExists = true, FileName = "java.exe" };
        if (dialog.ShowDialog(this) != true) return;
        _ = AddJavaSettingsAsync(dialog.FileName);
    }

    private async Task AddJavaSettingsAsync(string path)
    {
        try
        {
            if (!string.Equals(Path.GetFileName(path), "java.exe", StringComparison.OrdinalIgnoreCase))
            {
                var sibling = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, "java.exe");
                if (!File.Exists(sibling)) { ShowChocoMessage("请选择 Java 程序", "请选中 java.exe；若选择的是 javaw.exe，请确认同一文件夹中也有 java.exe。"); return; }
                path = sibling;
            }
            var normalized = Path.GetFullPath(path);
            if (_services.JavaManager.Entries.Any(entry => string.Equals(entry.Installation.JavaExePath, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                ShowToast("这个 Java 已经在列表里了");
                return;
            }
            var entry = await _services.JavaManager.AddManualAsync(path);
            if (entry is null) { ShowChocoMessage("无法添加 Java", "无法解析这个文件的 Java 信息，请确认它是有效的 Java 运行时。"); return; }
            RefreshJavaSettingsSection();
            ShowToast("已添加 Java");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowToast($"未能把 Java 加入列表：{exception.Message}");
        }
    }

}
