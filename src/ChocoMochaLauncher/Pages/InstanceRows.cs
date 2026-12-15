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
    private Border BuildInstanceRow(MinecraftInstance instance, Action refreshRows)
    {
        var isFavorite = _services.InstanceCatalog.IsFavorite(instance);
        var isCurrent = string.Equals(_services.InstanceCatalog.GetCurrentInstanceKey(), instance.Key, StringComparison.OrdinalIgnoreCase);
        var isRunning = _services.GameLauncher.IsInstanceRunning(instance.Key);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var accent = new Border { Width = 3, Background = (Brush)FindResource("BrushOrange500"), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 8), Opacity = isCurrent ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(accent);
        var icon = new Border
        {
            Width = 42,
            Height = 42,
            Background = instance.IsBroken ? (Brush)FindResource("BrushCream200") : Brushes.Transparent,
            CornerRadius = instance.IsBroken ? (CornerRadius)FindResource("RadiusMedium") : new CornerRadius(0),
            Child = instance.IsBroken || instance.MinecraftVersion is null
                ? PixelMark(26)
                : InstanceIconAssets.CreateForInstance(instance, _services.InstanceCatalog.GetIcon(instance), 38),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 1);
        row.Children.Add(icon);

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        if (string.Equals(instance.InstallKind, "modpack", StringComparison.OrdinalIgnoreCase))
            labels.Children.Add(Badge("整合包", "BrushOrange200", "BrushOrange700", new Thickness(0, 0, 0, 4)));
        var nameLine = new StackPanel { Orientation = Orientation.Horizontal };
        nameLine.Children.Add(TextSingle(_services.InstanceCatalog.GetDisplayName(instance), 16, FontWeights.SemiBold, "BrushTextPrimary"));
        if (isCurrent)
        {
            nameLine.Children.Add(Badge("当前", "BrushOrange200", "BrushOrange700", new Thickness(8, 0, 0, 0)));
        }
        if (isRunning)
        {
            nameLine.Children.Add(Badge("运行中", "BrushSuccessSoft", "BrushSuccess", new Thickness(8, 0, 0, 0)));
        }
        labels.Children.Add(nameLine);
        var subtitle = instance.IsBroken
            ? $"{instance.FolderName} · {instance.Error ?? "无法读取版本"}"
            : $"{instance.FolderName} · {instance.MinecraftVersion ?? "Minecraft 版本未知"}";
        labels.Children.Add(TextSingle(subtitle, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(labels, 2);
        row.Children.Add(labels);

        var loader = Badge(instance.IsBroken ? "损坏" : instance.Loader, instance.IsBroken ? "BrushCream200" : "BrushOrange200", instance.IsBroken ? "BrushDanger" : "BrushOrange700");
        loader.ToolTip = instance.IsBroken ? instance.Error : instance.LoaderDisplay;
        loader.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(loader, 3);
        row.Children.Add(loader);

        var quickLaunch = ActionButton(
            isRunning ? "日志" : "启动",
            isRunning ? "SecondaryButton" : "PrimaryButton",
            async (_, args) =>
            {
                args.Handled = true;
                await StartLaunchInstanceAsync(instance);
            },
            new Thickness(8, 0, 0, 0));
        quickLaunch.Height = 32;
        quickLaunch.MinWidth = 60;
        quickLaunch.Padding = new Thickness(10, 0, 10, 0);
        quickLaunch.IsEnabled = !instance.IsBroken || isRunning;
        quickLaunch.ToolTip = instance.IsBroken && !isRunning
            ? instance.Error ?? "实例已损坏，无法启动"
            : isRunning ? "查看运行日志" : $"启动 {_services.InstanceCatalog.GetDisplayName(instance)}";
        System.Windows.Automation.AutomationProperties.SetName(quickLaunch, $"{(isRunning ? "查看日志" : "启动")} {_services.InstanceCatalog.GetDisplayName(instance)}");
        Grid.SetColumn(quickLaunch, 4);
        row.Children.Add(quickLaunch);

        var favoriteIcon = CreateStarIcon(isFavorite);
        var favorite = new Button
        {
            Content = favoriteIcon,
            Style = (Style)FindResource("FavoriteButton"),
            Tag = isFavorite ? "Favorite" : null,
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = isFavorite ? "取消收藏" : "收藏"
        };
        System.Windows.Automation.AutomationProperties.SetName(favorite, $"{(isFavorite ? "取消收藏" : "收藏")} {_services.InstanceCatalog.GetDisplayName(instance)}");
        System.Windows.Automation.AutomationProperties.SetLiveSetting(favorite, System.Windows.Automation.AutomationLiveSetting.Polite);
        favorite.Click += async (_, args) =>
        {
            args.Handled = true;
            var oldValue = _services.InstanceCatalog.IsFavorite(instance);
            try
            {
                await _services.InstanceCatalog.SetFavoriteAsync(instance, !oldValue);
                refreshRows();
            }
            catch (Exception)
            {
                ShowToast("收藏失败，请重试");
            }
        };
        Grid.SetColumn(favorite, 5);
        row.Children.Add(favorite);

        var more = new Button
        {
            Content = ChocoIcons.MoreDots(16, (Brush)FindResource("BrushTextSecondary")),
            Style = (Style)FindResource("IconButtonSmall"),
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = "更多操作"
        };
        System.Windows.Automation.AutomationProperties.SetName(more, $"更多操作 {_services.InstanceCatalog.GetDisplayName(instance)}");
        Grid.SetColumn(more, 6);
        row.Children.Add(more);

        var card = new Border
        {
            Style = (Style)FindResource("InstanceCardStyle"),
            Padding = new Thickness(12, 12, 12, 12),
            Margin = new Thickness(0, 0, 6, 8),
            Child = row,
            Cursor = Cursors.Hand,
            Focusable = true,
            ToolTip = isCurrent
                ? "当前实例：Mod 与资源包将默认安装到此实例。单击查看详情，右键打开更多操作"
                : "单击查看实例详情，右键打开更多操作"
        };
        KeyboardNavigation.SetIsTabStop(card, true);
        card.MouseEnter += (_, _) => { accent.Opacity = isCurrent || !instance.IsBroken ? 1 : 0; if (instance.IsBroken) icon.Background = (Brush)FindResource("BrushCream100"); };
        card.MouseLeave += (_, _) => { accent.Opacity = isCurrent ? 1 : 0; if (instance.IsBroken) icon.Background = (Brush)FindResource("BrushCream200"); };
        card.MouseLeftButtonUp += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && IsInsideButton(source)) return;
            _ = OpenInstanceDetailsAsync(instance);
        };
        card.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter) { args.Handled = true; _ = OpenInstanceDetailsAsync(instance); }
        };

        var menu = new ContextMenu();
        var launch = new MenuItem { Header = isRunning ? "查看运行日志" : "启动该实例", Icon = MenuIcon("M5 12H19M12 5L19 12L12 19"), IsEnabled = !instance.IsBroken };
        launch.Click += async (_, _) => await StartLaunchInstanceAsync(instance);
        menu.Items.Add(launch);
        if (isRunning)
        {
            var stopItem = new MenuItem { Header = "终止游戏进程", Icon = MenuIcon("M6 6H18V18H6Z") };
            stopItem.Click += (_, _) =>
            {
                if (_services.GameLauncher.GetLatestSession(instance.Key)?.Stop() == true) ShowToast("已发送停止信号", BannerTone.Warning);
            };
            menu.Items.Add(stopItem);
        }
        var exportItem = new MenuItem { Header = "导出启动脚本…", Icon = MenuIcon("M8 6H20M8 12H20M8 18H16"), IsEnabled = !instance.IsBroken };
        exportItem.Click += async (_, _) => await ExportInstanceLaunchScriptAsync(instance);
        menu.Items.Add(exportItem);
        menu.Items.Add(new Separator());
        var rename = new MenuItem { Header = "改名…", Icon = MenuIcon("M4 20H8L19 9L15 5L4 16V20Z") };
        rename.Click += async (_, _) =>
        {
            var name = ShowNamePrompt("重命名实例", _services.InstanceCatalog.GetDisplayName(instance));
            if (name is null) return;
            try
            {
                await _services.InstanceCatalog.RenameInstanceAsync(instance, name);
                refreshRows();
            }
            catch (Exception exception)
            {
                ShowChocoMessage("无法重命名", exception.Message);
            }
        };
        menu.Items.Add(rename);
        var open = new MenuItem { Header = "打开实例所在文件夹", Icon = MenuIcon("M4 5H10L12 7H20V19H4V5Z") };
        open.Click += (_, _) => OpenInExplorer(instance.Path);
        menu.Items.Add(open);
        var vsCode = new MenuItem { Header = "用 VS Code 打开", Icon = MenuIcon("M8 6L2 12L8 18M16 6L22 12L16 18M14 4L10 20") };
        ToolTipService.SetShowOnDisabled(vsCode, true);
        ApplyVsCodeMenuState(vsCode, _services.VsCodeLocator.GetSnapshot());
        vsCode.Click += async (_, _) =>
        {
            try
            {
                var opened = await _services.VsCodeLocator.OpenFolderAsync(instance.Path);
                if (!opened)
                {
                    ShowToast("无法启动 VS Code，请在「设置 → 通用」重新检测或检查路径", BannerTone.Warning);
                    _ = _services.VsCodeLocator.DetectAsync(force: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                ShowToast("无法启动 VS Code，请在「设置 → 通用」重新检测或检查路径", BannerTone.Warning);
                _ = _services.VsCodeLocator.DetectAsync(force: true);
            }
        };
        menu.Opened += (_, _) =>
        {
            var snapshot = _services.VsCodeLocator.GetSnapshot();
            ApplyVsCodeMenuState(vsCode, snapshot);
            if (_services.VsCodeLocator.IsCacheStale && !_services.VsCodeLocator.IsScanning)
            {
                _ = RefreshVsCodeMenuItemAsync(vsCode);
            }
        };
        menu.Items.Add(vsCode);
        menu.Items.Add(new Separator());
        var settings = new MenuItem { Header = "实例设置…", Icon = MenuIcon("M12 3V21M3 12H21") };
        settings.Click += (_, _) => _ = OpenInstanceDetailsAsync(instance);
        menu.Items.Add(settings);
        var copy = new MenuItem { Header = "复制实例路径", Icon = MenuIcon("M8 8H20V20H8V8ZM4 4H16V8H8V16H4V4Z") };
        copy.Click += (_, _) =>
        {
            Clipboard.SetText(instance.Path);
            ShowToast("实例路径已复制");
        };
        menu.Items.Add(copy);
        menu.Items.Add(new Separator());
        var deleteHeader = new Grid { MinWidth = 208 };
        deleteHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        deleteHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        deleteHeader.Children.Add(Type.ForSize(Directory.Exists(instance.Path) ? "删除该实例" : "从实例库移除", 13, FontWeights.SemiBold, (Brush)FindResource("BrushDanger")));
        var shiftHint = new Border { Background = (Brush)FindResource("BrushDangerSoft"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0), Child = Type.Caption("Shift+左键") };
        Grid.SetColumn(shiftHint, 1);
        deleteHeader.Children.Add(shiftHint);
        var deleteIcon = MenuIcon("M6 6H18M9 6V4H15V6M8 9V18M12 9V18M16 9V18M6 6L7 20H17L18 6");
        deleteIcon.Stroke = (Brush)FindResource("BrushDanger");
        var deleteItem = new MenuItem { Header = deleteHeader, Icon = deleteIcon, Style = (Style)FindResource("ChocoDangerMenuItem"), IsEnabled = !isRunning, ToolTip = isRunning ? "实例运行中，请先关闭游戏" : Directory.Exists(instance.Path) ? "移入 Windows 回收站" : "只移除实例库记录" };
        var shiftDelete = false;
        deleteItem.PreviewMouseLeftButtonDown += (_, args) =>
        {
            shiftDelete = args.ChangedButton == MouseButton.Left && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        };
        deleteItem.Click += async (_, _) =>
        {
            var skipConfirmation = shiftDelete;
            shiftDelete = false;
            await DeleteInstanceFromMenuAsync(instance, skipConfirmation);
        };
        menu.Items.Add(deleteItem);
        more.ContextMenu = menu;
        more.Click += (_, args) =>
        {
            args.Handled = true;
            menu.PlacementTarget = more;
            menu.IsOpen = true;
        };
        card.ContextMenu = menu;
        return card;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is ButtonBase) return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private System.Windows.Shapes.Path CreateStarIcon(bool filled)
    {
        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M12,2.5 L14.85,8.25 L21.2,9.17 L16.6,13.65 L17.7,20 L12,17 L6.3,20 L7.4,13.65 L2.8,9.17 L9.15,8.25 Z"),
            Fill = filled ? (Brush)FindResource("BrushOrange500") : Brushes.Transparent,
            Stroke = (Brush)FindResource(filled ? "BrushOrange500" : "BrushCocoa400"),
            StrokeThickness = 1.6,
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform
        };
    }

    private System.Windows.Shapes.Path MenuIcon(string data) => new()
    {
        Data = Geometry.Parse(data),
        Width = 18,
        Height = 18,
        Stretch = Stretch.Uniform,
        Stroke = (Brush)FindResource("BrushCocoa500"),
        StrokeThickness = 1.5,
        Fill = Brushes.Transparent
    };

    private void ApplyVsCodeMenuState(MenuItem vsCode, VsCodeDetectionState state)
    {
        if (state.IsAvailable)
        {
            vsCode.IsEnabled = true;
            vsCode.Tag = null;
            const string enabledTip = "在 VS Code 中打开此实例文件夹";
            vsCode.ToolTip = enabledTip;
            System.Windows.Automation.AutomationProperties.SetHelpText(vsCode, enabledTip);
            return;
        }

        vsCode.IsEnabled = false;
        vsCode.Tag = Badge(state.InvalidManualReason is not null ? "路径无效" : "未安装", "BrushMenuBadgeSurface", "BrushMenuDisabledText");
        var disabledTip = state.InvalidManualReason is not null
            ? "手动指定的 VS Code 路径无效。请在「设置 → 通用」点击自动检测或重新指定 Code.exe。"
            : "未检测到 Visual Studio Code。可在「设置 → 通用」点击自动检测或手动指定 Code.exe。";
        vsCode.ToolTip = disabledTip;
        System.Windows.Automation.AutomationProperties.SetHelpText(vsCode, disabledTip);
    }

    private async Task RefreshVsCodeMenuItemAsync(MenuItem vsCode)
    {
        try
        {
            var result = await _services.VsCodeLocator.DetectAsync(force: false);
            await Dispatcher.InvokeAsync(() => ApplyVsCodeMenuState(vsCode, result.State));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
        }
    }

}
