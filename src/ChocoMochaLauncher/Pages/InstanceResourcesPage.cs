using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private InstanceResourceKind _instanceResourceKind = InstanceResourceKind.Mods;
    private string _instanceResourceSearch = string.Empty;
    private bool _instanceResourceEnabledOnly;
    private int _instanceResourceLoadGeneration;

    private UIElement BuildInstanceResourcesPanel(MinecraftInstance instance)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        InstanceResourceScanResult? latestScan = null;

        var summaryLine = TextSingle("正在准备扫描实例资源…", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(4, 0, 0, 12));
        var bannerHost = new ContentControl { Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed };
        var listHost = new ContentControl
        {
            MinHeight = 160,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };

        var searchBox = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Width = 240,
            Height = 40,
            Text = _instanceResourceSearch,
            Tag = "搜索名称或 Mod ID…",
            Margin = new Thickness(0, 0, 8, 8)
        };
        AutomationProperties.SetName(searchBox, "搜索实例资源");

        var enabledOnlyCheck = new CheckBox
        {
            Style = (Style)FindResource("ChocoCheckBox"),
            Content = "仅看已启用",
            IsChecked = _instanceResourceEnabledOnly,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 12, 8),
            Visibility = _instanceResourceKind == InstanceResourceKind.Saves ? Visibility.Collapsed : Visibility.Visible
        };
        AutomationProperties.SetName(enabledOnlyCheck, "仅查看已启用资源");

        var importButton = ActionButton("导入文件…", "SecondaryButton", async (_, _) => await ImportInstanceResourcesAsync(instance), new Thickness(0, 0, 8, 8));
        importButton.Height = 36;
        importButton.Visibility = _instanceResourceKind == InstanceResourceKind.Saves ? Visibility.Collapsed : Visibility.Visible;

        var refreshButton = ActionButton("刷新", "SecondaryButton", async (_, _) => await ReloadResourcesAsync(), new Thickness(0, 0, 8, 8));
        refreshButton.Height = 36;

        var openFolderButton = ActionButton("打开文件夹", "SecondaryButton", (_, _) =>
        {
            var folder = _services.InstanceCatalog.ResolveInstanceFolder(instance, InstanceResourceManager.MapFolderKind(_instanceResourceKind));
            if (string.IsNullOrWhiteSpace(folder))
            {
                ShowToast("无法确定当前资源目录", BannerTone.Warning);
                return;
            }
            Directory.CreateDirectory(folder);
            OpenInExplorer(folder);
        }, new Thickness(0, 0, 0, 8));
        openFolderButton.Height = 36;

        var tabs = ChocoSegmentedTabs.Create(
            ["模组", "资源包", "光影包", "存档"],
            ResourceKindLabel(_instanceResourceKind),
            selected =>
            {
                _instanceResourceKind = ParseResourceKind(selected);
                enabledOnlyCheck.Visibility = _instanceResourceKind == InstanceResourceKind.Saves ? Visibility.Collapsed : Visibility.Visible;
                importButton.Visibility = _instanceResourceKind == InstanceResourceKind.Saves ? Visibility.Collapsed : Visibility.Visible;
                _ = ReloadResourcesAsync();
            });
        tabs.HorizontalAlignment = HorizontalAlignment.Left;

        var actionsRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        actionsRow.Children.Add(searchBox);
        actionsRow.Children.Add(enabledOnlyCheck);
        actionsRow.Children.Add(importButton);
        actionsRow.Children.Add(refreshButton);
        actionsRow.Children.Add(openFolderButton);

        var toolbarStack = new StackPanel();
        toolbarStack.Children.Add(tabs);
        toolbarStack.Children.Add(actionsRow);
        var toolbarCard = Card(toolbarStack, new Thickness(16), new Thickness(0, 0, 0, 12));
        Grid.SetRow(toolbarCard, 0);
        root.Children.Add(toolbarCard);
        Grid.SetRow(bannerHost, 1);
        root.Children.Add(bannerHost);
        Grid.SetRow(summaryLine, 2);
        root.Children.Add(summaryLine);
        Grid.SetRow(listHost, 3);
        root.Children.Add(listHost);

        void RenderFiltered()
        {
            if (latestScan is null) return;
            if (!string.IsNullOrWhiteSpace(latestScan.Error))
            {
                bannerHost.Content = ChocoBanner.Create(BannerTone.Danger, "无法读取资源目录", latestScan.Error);
                bannerHost.Visibility = Visibility.Visible;
                summaryLine.Text = ResourceKindLabel(latestScan.Kind);
                listHost.Content = EmptyCard("资源目录不可用", latestScan.Error, null, null);
                return;
            }

            if (latestScan.DuplicateModIds.Count > 0)
            {
                bannerHost.Content = ChocoBanner.Create(
                    BannerTone.Warning,
                    "检测到重复 Mod ID",
                    $"以下 Mod ID 在已启用列表中出现多次：{string.Join("、", latestScan.DuplicateModIds)}。建议禁用多余版本以避免冲突。");
                bannerHost.Visibility = Visibility.Visible;
            }
            else
            {
                bannerHost.Content = null;
                bannerHost.Visibility = Visibility.Collapsed;
            }

            var query = _instanceResourceSearch.Trim();
            var filtered = latestScan.Items
                .Where(item => (!_instanceResourceEnabledOnly || _instanceResourceKind == InstanceResourceKind.Saves || item.IsEnabled))
                .Where(item => string.IsNullOrEmpty(query)
                    || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || item.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(item.ModId) && item.ModId.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            var enabledCount = latestScan.Items.Count(item => item.IsEnabled);
            var folderDisplay = latestScan.FolderPath ?? "未知";
            summaryLine.Text = latestScan.Kind == InstanceResourceKind.Saves
                ? $"共 {latestScan.Items.Count} 个存档 · 目录：{folderDisplay}"
                : $"共 {latestScan.Items.Count} 项（已启用 {enabledCount} 项）· 显示 {filtered.Length} 项 · 目录：{folderDisplay}";

            if (filtered.Length == 0)
            {
                var isSearching = !string.IsNullOrEmpty(query) || (_instanceResourceEnabledOnly && latestScan.Items.Count > 0);
                listHost.Content = isSearching
                    ? EmptyCard("没有匹配的筛选结果", "调整搜索关键词或取消「仅看已启用」试试。", "清空筛选", (_, _) =>
                    {
                        _instanceResourceSearch = string.Empty;
                        _instanceResourceEnabledOnly = false;
                        searchBox.Text = string.Empty;
                        enabledOnlyCheck.IsChecked = false;
                        RenderFiltered();
                    })
                    : EmptyCard(
                        $"当前没有{ResourceKindLabel(latestScan.Kind)}",
                        latestScan.Kind == InstanceResourceKind.Saves
                            ? "进入游戏创建新世界，或在下载中心安装数据包到已有存档。"
                            : $"可点击上方「导入文件…」，或前往下载中心安装{ResourceKindLabel(latestScan.Kind)}。",
                        "去下载中心",
                        (_, _) =>
                        {
                            _downloadActiveTab = ResourceKindToDownloadTab(latestScan.Kind);
                            _ = NavigateAsync(LauncherPage.Downloads);
                        });
                return;
            }

            listHost.Content = BuildVirtualizedResourceList(instance, filtered, async () => await ReloadResourcesAsync());
        }

        async Task ReloadResourcesAsync()
        {
            var generation = ++_instanceResourceLoadGeneration;
            var kind = _instanceResourceKind;
            summaryLine.Text = $"正在扫描{ResourceKindLabel(kind)}…";
            bannerHost.Content = null;
            bannerHost.Visibility = Visibility.Collapsed;
            var skeletons = new StackPanel();
            for (var i = 0; i < 3; i++)
                skeletons.Children.Add(CreateSkeletonRow(64, new Thickness(0, 0, 0, 8)));
            listHost.Content = skeletons;

            try
            {
                var scanned = await Task.Run(() => InstanceResourceManager.Scan(_services.InstanceCatalog, instance, kind));
                if (generation != _instanceResourceLoadGeneration) return;
                latestScan = scanned;
                RenderFiltered();
            }
            catch (Exception exception)
            {
                if (generation != _instanceResourceLoadGeneration) return;
                bannerHost.Content = ChocoBanner.Create(BannerTone.Danger, "扫描资源失败", exception.Message);
                listHost.Content = null;
            }
        }

        async Task ImportInstanceResourcesAsync(MinecraftInstance targetInstance)
        {
            var kind = _instanceResourceKind;
            if (kind == InstanceResourceKind.Saves) return;
            var folder = _services.InstanceCatalog.ResolveInstanceFolder(targetInstance, InstanceResourceManager.MapFolderKind(kind));
            if (string.IsNullOrWhiteSpace(folder))
            {
                ShowChocoMessage("无法导入", "找不到该实例对应的目标目录。");
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = $"导入{ResourceKindLabel(kind)}",
                Multiselect = true,
                Filter = kind == InstanceResourceKind.Mods
                    ? "Mod JAR 文件 (*.jar)|*.jar|所有文件 (*.*)|*.*"
                    : "资源包 / 光影压缩包 (*.zip)|*.zip|所有文件 (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                Directory.CreateDirectory(folder);
                var imported = 0;
                var skipped = 0;
                foreach (var source in dialog.FileNames)
                {
                    var dest = Path.Combine(folder, Path.GetFileName(source));
                    if (File.Exists(dest))
                    {
                        skipped++;
                        continue;
                    }
                    File.Copy(source, dest, overwrite: false);
                    imported++;
                }
                ShowToast($"已导入 {imported} 个文件{(skipped > 0 ? $"，跳过 {skipped} 个同名文件" : string.Empty)}");
                await ReloadResourcesAsync();
            }
            catch (Exception exception)
            {
                ShowChocoMessage("导入文件失败", exception.Message);
            }
        }

        searchBox.TextChanged += (_, _) =>
        {
            _instanceResourceSearch = searchBox.Text;
            RenderFiltered();
        };
        enabledOnlyCheck.Checked += (_, _) =>
        {
            _instanceResourceEnabledOnly = true;
            RenderFiltered();
        };
        enabledOnlyCheck.Unchecked += (_, _) =>
        {
            _instanceResourceEnabledOnly = false;
            RenderFiltered();
        };

        var initialLoaded = false;
        root.Loaded += (_, _) =>
        {
            if (initialLoaded) return;
            initialLoaded = true;
            _ = ReloadResourcesAsync();
        };
        return root;
    }

    private ListBox BuildVirtualizedResourceList(MinecraftInstance instance, InstanceResourceItem[] items, Func<Task> reload)
    {
        var itemContainerStyle = new Style(typeof(ListBoxItem));
        itemContainerStyle.Setters.Add(new Setter(FocusableProperty, false));
        itemContainerStyle.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 0, 8)));
        itemContainerStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(0)));
        itemContainerStyle.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
        var presenterTemplate = new ControlTemplate(typeof(ListBoxItem))
        {
            VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
        };
        itemContainerStyle.Setters.Add(new Setter(TemplateProperty, presenterTemplate));

        var list = new ListBox
        {
            ItemsSource = items,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 16),
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ItemContainerStyle = itemContainerStyle
        };
        list.SetValue(ScrollViewer.CanContentScrollProperty, true);
        list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        list.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        list.SetValue(VirtualizingPanel.IsVirtualizingProperty, true);
        list.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        list.SetValue(VirtualizingPanel.ScrollUnitProperty, ScrollUnit.Pixel);
        AutomationProperties.SetName(list, "实例资源列表");

        var template = new DataTemplate(typeof(InstanceResourceItem));
        var factory = new FrameworkElementFactory(typeof(ResourceRowPresenter));
        factory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is ResourceRowPresenter presenter)
            {
                presenter.RowFactory = item => BuildResourceItemRow(instance, item, reload);
                presenter.RefreshRow();
            }
        }));
        template.VisualTree = factory;
        list.ItemTemplate = template;
        return list;
    }

    private UIElement BuildResourceItemRow(MinecraftInstance instance, InstanceResourceItem item, Func<Task> reload)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var titleLine = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameBlock = TextSingle(
            item.DisplayName,
            14,
            FontWeights.SemiBold,
            item.IsEnabled ? "BrushTextPrimary" : "BrushTextTertiary",
            new Thickness(0, 0, 8, 0));
        titleLine.Children.Add(nameBlock);
        if (!item.IsEnabled)
            titleLine.Children.Add(BadgeControls.Neutral("已禁用"));
        else if (item.LoaderHint is not null)
            titleLine.Children.Add(item.Kind == InstanceResourceKind.Mods ? BadgeControls.Orange(item.LoaderHint) : BadgeControls.Neutral(item.LoaderHint));
        if (item.IsDuplicateModId)
        {
            var dupBadge = BadgeControls.Warning("重复 ID");
            dupBadge.Margin = new Thickness(8, 0, 0, 0);
            titleLine.Children.Add(dupBadge);
        }
        info.Children.Add(titleLine);

        var metaParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.ModId)) metaParts.Add($"ID: {item.ModId}");
        if (!string.IsNullOrWhiteSpace(item.Version)) metaParts.Add($"v{item.Version}");
        if (item.SizeBytes > 0) metaParts.Add(FormatBytes(item.SizeBytes));
        metaParts.Add(item.FileName);
        info.Children.Add(TextSingle(string.Join(" · ", metaParts), 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));

        if (!string.IsNullOrWhiteSpace(item.Description))
            info.Children.Add(TextSingle(item.Description!, 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 2, 0, 0)));

        grid.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (item.CanToggleEnable)
        {
            var toggle = ActionButton(item.IsEnabled ? "禁用" : "启用", "SecondaryButton", async (_, _) =>
            {
                if (_services.GameLauncher.IsInstanceRunning(instance.Key))
                {
                    ShowChocoMessage("实例正在运行", "游戏运行时可能锁定已加载的资源文件，请先关闭游戏再切换状态。");
                    return;
                }
                try
                {
                    InstanceResourceManager.ToggleEnable(item.FullPath);
                    ShowToast(item.IsEnabled ? $"已禁用：{item.DisplayName}" : $"已启用：{item.DisplayName}");
                    await reload();
                }
                catch (Exception exception)
                {
                    ShowChocoMessage("无法切换状态", exception.Message);
                }
            }, new Thickness(0, 0, 8, 0));
            toggle.Height = 32;
            toggle.Padding = new Thickness(12, 0, 12, 0);
            AutomationProperties.SetName(toggle, $"{(item.IsEnabled ? "禁用" : "启用")} {item.DisplayName}");
            actions.Children.Add(toggle);
        }

        var delete = ActionButton("删除", "SecondaryButton", async (_, _) =>
        {
            if (_services.GameLauncher.IsInstanceRunning(instance.Key))
            {
                ShowChocoMessage("实例正在运行", "游戏运行时可能占用资源文件，请先关闭游戏后再移到回收站。");
                return;
            }
            if (!ShowChocoConfirm("移到回收站", $"确定将「{item.DisplayName}」（{item.FileName}）移到 Windows 回收站吗？可以在系统回收站中恢复。"))
                return;
            try
            {
                InstanceResourceManager.DeleteToRecycleBin(item);
                ShowToast($"已移到回收站：{item.DisplayName}");
                await reload();
            }
            catch (Exception exception)
            {
                ShowChocoMessage("无法移到回收站", exception.Message);
            }
        });
        delete.Height = 32;
        delete.Padding = new Thickness(12, 0, 12, 0);
        AutomationProperties.SetName(delete, $"将 {item.DisplayName} 移到回收站");
        actions.Children.Add(delete);

        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        return new Border
        {
            Style = (Style)FindResource("InstanceCardStyle"),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 12, 0),
            Child = grid
        };
    }

    private static string ResourceKindLabel(InstanceResourceKind kind) => kind switch
    {
        InstanceResourceKind.Mods => "模组",
        InstanceResourceKind.ResourcePacks => "资源包",
        InstanceResourceKind.ShaderPacks => "光影包",
        InstanceResourceKind.Saves => "存档",
        _ => "模组"
    };

    private static InstanceResourceKind ParseResourceKind(string label) => label switch
    {
        "资源包" => InstanceResourceKind.ResourcePacks,
        "光影包" => InstanceResourceKind.ShaderPacks,
        "存档" => InstanceResourceKind.Saves,
        _ => InstanceResourceKind.Mods
    };

    private static string ResourceKindToDownloadTab(InstanceResourceKind kind) => kind switch
    {
        InstanceResourceKind.ResourcePacks => "资源包",
        InstanceResourceKind.ShaderPacks => "光影包",
        InstanceResourceKind.Saves => "数据包",
        _ => "模组"
    };
}
