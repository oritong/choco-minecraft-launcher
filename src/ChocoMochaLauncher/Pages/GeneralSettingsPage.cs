using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using Microsoft.Win32;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private bool _vsCodeInitialScanStarted;
    private bool _vsCodeScanInProgress;
    private bool _vsCodeScanSkeletonVisible;

    private UIElement BuildGeneralSettingsSection()
    {
        var content = NewPageContent();
        var state = _services.VsCodeLocator.GetSnapshot();
        var isScanning = _vsCodeScanInProgress || _services.VsCodeLocator.IsScanning;

        var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.Children.Add(TextSingle("通用", 24, FontWeights.SemiBold, "BrushTextPrimary"));
        content.Children.Add(heading);

        content.Children.Add(SectionHeading("外部工具", null, null, null, new Thickness(0, 0, 0, 12)));

        var cardBody = new StackPanel();
        if (_vsCodeScanSkeletonVisible)
        {
            cardBody.Children.Add(CreateSkeletonRow(64, new Thickness(0)));
        }
        else
        {
            cardBody.Children.Add(BuildVsCodeHeaderRow(state, isScanning));

            var actionRow = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            var autoDetect = ActionButton(
                isScanning ? "检测中…" : "自动检测",
                "SecondaryButton",
                async (_, _) => await DetectVsCodeSettingsAsync(showToast: true, force: true),
                new Thickness(0, 0, 8, 8));
            autoDetect.IsEnabled = !isScanning;
            autoDetect.ToolTip = "重新扫描注册表、常见安装目录、PATH、where code、WindowsApps 与固定磁盘根目录";
            AutomationProperties.SetName(autoDetect, "自动检测 VS Code");
            actionRow.Children.Add(autoDetect);

            var browse = ActionButton(
                "手动指定",
                "PrimaryButton",
                (_, _) => BrowseVsCodeExecutable(),
                new Thickness(0, 0, 8, 8));
            browse.IsEnabled = !isScanning;
            browse.ToolTip = "手动选择 Code.exe、Code - Insiders.exe 或 code.cmd";
            AutomationProperties.SetName(browse, "手动指定 VS Code 路径");
            actionRow.Children.Add(browse);

            if (state.Active is { IsStillAvailable: true } active)
            {
                var openFolder = ActionButton(
                    "打开文件夹",
                    "SecondaryButton",
                    (_, _) => OpenInExplorer(active.DisplayFolder),
                    new Thickness(0, 0, 8, 8));
                openFolder.ToolTip = active.DisplayFolder;
                AutomationProperties.SetName(openFolder, "打开 VS Code 所在文件夹");
                actionRow.Children.Add(openFolder);
            }

            if (state.HasManualOverride)
            {
                var resetAuto = ActionButton(
                    "恢复自动",
                    "SecondaryButton",
                    async (_, _) => await ClearManualVsCodePathAsync(),
                    new Thickness(0, 0, 0, 8));
                resetAuto.IsEnabled = !isScanning;
                resetAuto.ToolTip = "清除手动指定的路径，改回自动检测结果";
                AutomationProperties.SetName(resetAuto, "恢复自动检测 VS Code");
                actionRow.Children.Add(resetAuto);
            }

            cardBody.Children.Add(actionRow);

            if (state.Candidates.Count > 1)
            {
                cardBody.Children.Add(BuildVsCodeCandidatesPanel(state, isScanning));
            }
        }

        content.Children.Add(Card(cardBody, new Thickness(20), new Thickness(0, 0, 0, 8)));
        content.Children.Add(TextMulti(
            "自动检测会依次检查注册表（App Paths / 安装信息 / 协议关联）、常见安装目录、PATH、where code、WindowsApps 与各固定磁盘根目录。用于实例右键菜单「用 VS Code 打开」。",
            12,
            FontWeights.Normal,
            "BrushTextSecondary",
            new Thickness(4, 0, 0, 0)));

        return content;
    }

    private UIElement BuildVsCodeHeaderRow(VsCodeDetectionState state, bool isScanning)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconTile = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            Background = (Brush)FindResource(state.IsAvailable ? "BrushOrange100" : "BrushCream200"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = ChocoIcons.Create(
                ChocoIcons.Code,
                20,
                1.75,
                (Brush)FindResource(state.IsAvailable ? "BrushOrange700" : "BrushCocoa500"))
        };
        row.Children.Add(iconTile);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(TextSingle("Visual Studio Code", 16, FontWeights.SemiBold, "BrushTextPrimary"));

        var statusDetail = isScanning
            ? "正在扫描本机 Visual Studio Code 安装…"
            : state.InvalidManualReason is not null
                ? "手动指定的路径无效，可点击「自动检测」或重新选择"
                : state.Active is not null
                    ? state.Active.SummaryLine
                    : "未检测到 Visual Studio Code，安装后可点击「自动检测」";
        info.Children.Add(TextMulti(statusDetail, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));

        var pathText = state.InvalidManualReason
            ?? state.Active?.ExecutablePath
            ?? (state.LastCheckedUtc is null ? "尚未检测" : "未找到可用的 Code.exe 或 code.cmd");
        var pathColor = state.InvalidManualReason is not null ? "BrushDanger" : "BrushTextTertiary";
        var pathBlock = TextSingle(pathText, 12, FontWeights.Normal, pathColor, new Thickness(0, 4, 0, 0));
        pathBlock.ToolTip = pathText;
        info.Children.Add(pathBlock);

        Grid.SetColumn(info, 2);
        row.Children.Add(info);

        var badge = isScanning
            ? BadgeControls.Custom("检测中", StyleKeys.BrushInfoSoft, StyleKeys.BrushInfo)
            : state.InvalidManualReason is not null
                ? BadgeControls.Danger("路径无效")
                : state.HasManualOverride && state.IsAvailable
                    ? BadgeControls.Orange("手动指定")
                    : state.IsAvailable
                        ? BadgeControls.Success("已检测到")
                        : BadgeControls.Neutral("未安装");
        badge.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(badge, 4);
        row.Children.Add(badge);

        return row;
    }

    private UIElement BuildVsCodeCandidatesPanel(VsCodeDetectionState state, bool isScanning)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)FindResource("BrushCream200"),
            Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(TextSingle($"已发现 {state.Candidates.Count} 个可用安装", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 0, 0, 8)));

        foreach (var candidate in state.Candidates)
        {
            var isCurrent = state.Active is not null
                && string.Equals(state.Active.ExecutablePath, candidate.ExecutablePath, StringComparison.OrdinalIgnoreCase);

            var line = new Grid { Margin = new Thickness(12, 8, 12, 8) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(TextSingle(candidate.SummaryLine, 13, FontWeights.Medium, "BrushTextPrimary"));
            var sub = TextSingle(candidate.ExecutablePath, 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 0));
            sub.ToolTip = candidate.ExecutablePath;
            text.Children.Add(sub);
            line.Children.Add(text);

            UIElement trailing = isCurrent
                ? BadgeControls.Success("使用中")
                : ActionButton("选用", "SecondaryButton", async (_, _) => await ApplyManualVsCodePathAsync(candidate.ExecutablePath), new Thickness(0));
            if (trailing is Button pickButton)
            {
                pickButton.IsEnabled = !isScanning;
                AutomationProperties.SetName(pickButton, $"选用 {candidate.ExecutablePath}");
            }
            if (trailing is FrameworkElement trailingElement)
            {
                trailingElement.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(trailing, 2);
            line.Children.Add(trailing);

            var rowBorder = new Border
            {
                Background = (Brush)FindResource(isCurrent ? "BrushOrange100" : "BrushCream100"),
                CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
                Margin = new Thickness(0, 0, 0, 4),
                Focusable = true,
                Child = line
            };
            panel.Children.Add(rowBorder);
        }

        return panel;
    }

    private async Task DetectVsCodeSettingsAsync(bool showToast = true, bool force = false)
    {
        if (_vsCodeScanInProgress) return;
        try
        {
            _vsCodeScanInProgress = true;
            _vsCodeScanSkeletonVisible = false;
            RefreshGeneralSettingsSection();
            if (showToast) ShowToast("正在自动检测 VS Code…");

            var detectTask = _services.VsCodeLocator.DetectAsync(force: force);
            var delayTask = Task.Delay(250);
            if (await Task.WhenAny(detectTask, delayTask) == delayTask && !detectTask.IsCompleted)
            {
                _vsCodeScanSkeletonVisible = true;
                RefreshGeneralSettingsSection();
            }

            var result = await detectTask;
            _vsCodeScanInProgress = false;
            _vsCodeScanSkeletonVisible = false;
            RefreshGeneralSettingsSection();

            if (!showToast) return;

            var state = result.State;
            if (result.ClearedInvalidManualPath && state.Active is not null)
            {
                ShowToast($"已清除无效路径，并自动检测到 {state.Active.DisplayName}");
            }
            else if (state.InvalidManualReason is not null)
            {
                ShowToast("未检测到可用的 VS Code，且当前手动路径无效", BannerTone.Warning);
            }
            else if (state.HasManualOverride && state.Active is not null)
            {
                var found = state.Candidates.Count;
                ShowToast(found > 0
                    ? $"已检测到 {found} 个安装（当前使用手动指定路径）"
                    : "未自动检测到其他安装，当前手动路径可用");
            }
            else if (state.Active is not null)
            {
                ShowToast($"已检测到 {state.Active.SummaryLine}");
            }
            else
            {
                ShowToast("未检测到 Visual Studio Code，可点击「手动指定」选择 Code.exe");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _vsCodeScanInProgress = false;
            _vsCodeScanSkeletonVisible = false;
            RefreshGeneralSettingsSection();
            if (showToast) ShowToast($"VS Code 检测失败：{exception.Message}", BannerTone.Danger);
        }
    }

    private void BrowseVsCodeExecutable()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 Visual Studio Code 程序",
            Filter = "VS Code (Code.exe;Code - Insiders.exe;code.cmd)|Code.exe;Code - Insiders.exe;code.cmd|可执行文件 (*.exe;*.cmd)|*.exe;*.cmd",
            CheckFileExists = true,
            FileName = "Code.exe"
        };
        var activeFolder = _services.VsCodeLocator.GetSnapshot().Active?.DisplayFolder;
        if (!string.IsNullOrWhiteSpace(activeFolder) && Directory.Exists(activeFolder))
        {
            dialog.InitialDirectory = activeFolder;
        }
        if (dialog.ShowDialog(this) != true) return;
        _ = ApplyManualVsCodePathAsync(dialog.FileName);
    }

    private async Task ApplyManualVsCodePathAsync(string path)
    {
        try
        {
            var state = await _services.VsCodeLocator.SetManualPathAsync(path);
            RefreshGeneralSettingsSection();
            ShowToast($"已指定 VS Code：{state.Active?.ExecutablePath ?? path}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowChocoMessage("无法使用该路径", exception.Message);
        }
    }

    private async Task ClearManualVsCodePathAsync()
    {
        try
        {
            await _services.VsCodeLocator.SetManualPathAsync(null);
            await DetectVsCodeSettingsAsync(showToast: false);
            var active = _services.VsCodeLocator.GetSnapshot().Active;
            ShowToast(active is not null ? $"已恢复自动检测：{active.SummaryLine}" : "已清除手动指定路径，当前未检测到 VS Code");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ShowToast($"恢复自动检测失败：{exception.Message}", BannerTone.Danger);
        }
    }

    private void RefreshGeneralSettingsSection()
    {
        if (_settingsSection != SettingsSection.General) return;
        if (_settingsContentHost is not null && (_currentPage == LauncherPage.Settings || _settingsContentHost.IsLoaded))
        {
            _settingsContentHost.Content = BuildGeneralSettingsSection();
            return;
        }
        if (_currentPage == LauncherPage.Settings)
        {
            PageHost.Content = BuildSettingsPage();
        }
    }
}
