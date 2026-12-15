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
    private UIElement BuildDownloadsPage()
    {
        var content = new Grid { Margin = new Thickness(32, 24, 32, 48) };
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var tabs = new UniformGrid { Columns = 6, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        var resultsCard = Card(new StackPanel(), new Thickness(16));
        var body = (StackPanel)resultsCard.Child;
        _downloadResultsStatus = TextSingle("选择一个下载分类。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 8));
        _downloadResults = new StackPanel();
        body.Children.Add(_downloadResultsStatus);
        body.Children.Add(_downloadResults);

        if (_downloadActiveTab == "加载器") _downloadActiveTab = "游戏";
        _downloadTabButtons.Clear();
        foreach (var tab in new[] { "游戏", "模组", "整合包", "资源包", "光影包", "数据包" })
        {
            var tabButton = new Button
            {
                Content = tab,
                Style = (Style)FindResource("DownloadCategoryTabButton"),
                Tag = tab == _downloadActiveTab ? "Selected" : null,
                MinWidth = 88,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = tab
            };
            tabButton.Click += async (_, _) => await RunDownloadTabActionAsync(tab);
            _downloadTabButtons[tab] = tabButton;
            tabs.Children.Add(tabButton);
        }

        Grid.SetRow(tabs, 0);
        content.Children.Add(tabs);

        // The wrapper grid constrains the results card to the viewport width.
        _downloadScrollViewer = ScrollFactories.ChocoNested(new Grid { Children = { resultsCard } }, double.MaxValue, 0);
        _downloadScrollViewer.Focusable = false;
        _downloadScrollViewer.IsTabStop = false;
        Grid.SetRow(_downloadScrollViewer, 1);
        content.Children.Add(_downloadScrollViewer);
        return content;
    }

    private async Task RunDownloadTabActionAsync(string tab)
    {
        try
        {
            _downloadActiveTab = tab;
            foreach (var pair in _downloadTabButtons)
                pair.Value.Tag = pair.Key == tab ? "Selected" : null;
            await ShowDownloadTabAsync(tab);
        }
        catch (Exception exception)
        {
            ShowChocoMessage("无法打开下载分类", exception.Message);
            if (_downloadResultsStatus is not null)
            {
                _downloadResultsStatus.Text = $"无法打开{tab}：{exception.Message}";
                _downloadResultsStatus.Foreground = (Brush)FindResource("BrushDanger");
            }
        }
    }
    private async Task ShowDownloadTabAsync(string tab)
    {
        if (_downloadResults is null || _downloadResultsStatus is null) return;
        _communityImageCancellation?.Cancel();
        _communityImageCancellation?.Dispose();
        _communityImageCancellation = new CancellationTokenSource();
        var renderGeneration = ++_downloadTabRenderGeneration;
        _downloadActiveTab = tab;
        _downloadWorldPicker = null;
        _downloadResultsStatus.Foreground = (Brush)FindResource("BrushTextSecondary");
        _downloadResults.Children.Clear();
        switch (tab)
        {
            case "游戏": await LoadGameVersionCatalogAsync(renderGeneration); break;
            case "模组": await ShowCommunityTabAsync(CommunityResourceType.Mod, renderGeneration); break;
            case "整合包": await ShowModpackTabAsync(renderGeneration); break;
            case "资源包": await ShowCommunityTabAsync(CommunityResourceType.ResourcePack, renderGeneration); break;
            case "光影包": await ShowCommunityTabAsync(CommunityResourceType.ShaderPack, renderGeneration); break;
            case "数据包": await ShowCommunityTabAsync(CommunityResourceType.DataPack, renderGeneration); break;
        }
    }

    private async Task LoadGameVersionCatalogAsync(int renderGeneration)
    {
        if (_downloadResults is null || _downloadResultsStatus is null) return;
        _downloadResultsStatus.Text = "正在读取 Mojang 版本清单…";
        try
        {
            var folder = DefaultGameFolder();
            var versions = await _services.VersionCatalog.GetVersionsAsync(folder?.Path);
            if (!IsCurrentDownloadRender(renderGeneration, "游戏")) return;
            _downloadResultsStatus.Text = $"来自 Mojang 的真实版本清单 · {versions.Count} 个版本。";
            var search = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Tag = "搜索版本号，例如 1.21 或 26.3", Margin = new Thickness(0, 0, 0, 8), Height = 36 };
            _downloadResults.Children.Add(search);
            var host = new StackPanel();
            _downloadResults.Children.Add(host);
            var pinnedIds = new[] { "26.3", "26.1", "1.21.1", "1.20.1", "1.19.2", "1.18.2", "1.16.5", "1.12.2", "1.7.10" };
            var pinned = pinnedIds.Select(id => versions.FirstOrDefault(item => item.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).Where(item => item is not null).Cast<MinecraftVersionEntry>().ToArray();
            void Render()
            {
                host.Children.Clear();
                var query = search.Text.Trim();
                var filtered = versions.Where(item => string.IsNullOrWhiteSpace(query) || item.Id.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (string.IsNullOrWhiteSpace(query))
                {
                    var visiblePinned = pinned.Where(filtered.Contains).ToArray();
                    if (visiblePinned.Length > 0)
                    {
                        var heading = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        heading.Children.Add(TextSingle("置顶版本", 13, FontWeights.SemiBold, "BrushTextPrimary"));
                        var hint = TextSingle("常用安装版本", 12, FontWeights.Normal, "BrushTextTertiary"); Grid.SetColumn(hint, 1); heading.Children.Add(hint);
                        host.Children.Add(heading);
                        var pinnedGrid = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 12) };
                        foreach (var version in visiblePinned) pinnedGrid.Children.Add(BuildGameVersionRow(version, true));
                        host.Children.Add(pinnedGrid);
                    }
                    foreach (var category in new[] { 0, 1, 2, 3 })
                    {
                        var items = filtered.Where(item => GameVersionCategory(item) == category).OrderByDescending(item => item.ReleaseTime).ToArray();
                        if (items.Length == 0) continue;
                        var expanded = _expandedGameVersionCategories.Contains(category);
                        var toggle = new Button
                        {
                            Style = (Style)FindResource("SecondaryButton"),
                            HorizontalContentAlignment = HorizontalAlignment.Stretch,
                            Height = 44,
                            Margin = new Thickness(0, 4, 0, 8),
                            ToolTip = expanded ? "收起版本分组" : "展开版本分组"
                        };
                        var title = new Grid();
                        title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                        title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        title.Children.Add(BlockIcon(category, 24));
                        var titleText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        titleText.Children.Add(TextSingle(GameVersionCategoryName(items[0]), 13, FontWeights.SemiBold, "BrushTextPrimary"));
                        titleText.Children.Add(TextSingle(expanded ? "点击收起" : "点击展开", 12, FontWeights.Normal, "BrushTextTertiary"));
                        Grid.SetColumn(titleText, 1); title.Children.Add(titleText);
                        var rightMeta = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        rightMeta.Children.Add(TextSingle($"{items.Length}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 8, 0)));
                        rightMeta.Children.Add(ChocoIcons.Create(expanded ? ChocoIcons.ChevronUp : ChocoIcons.ChevronDown, 14, 1.6, (Brush)FindResource("BrushTextSecondary")));
                        Grid.SetColumn(rightMeta, 2); title.Children.Add(rightMeta);
                        toggle.Content = title;
                        toggle.Click += (_, _) =>
                        {
                            if (!_expandedGameVersionCategories.Add(category)) _expandedGameVersionCategories.Remove(category);
                            Render();
                        };
                        host.Children.Add(toggle);
                        if (expanded)
                        {
                            var rows = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                            foreach (var item in items) rows.Children.Add(BuildGameVersionRow(item, false));
                            host.Children.Add(rows);
                        }
                    }
                }
                else foreach (var item in filtered.OrderByDescending(item => item.ReleaseTime)) host.Children.Add(BuildGameVersionRow(item, false));
                if (host.Children.Count == 0) host.Children.Add(EmptyCard("没有匹配的版本", "清除搜索后恢复置顶版本和分类列表。", "清除搜索", (_, _) => search.Clear()));
            }
            search.TextChanged += (_, _) => Render();
            Render();
        }
        catch (Exception exception)
        {
            _downloadResultsStatus.Text = $"无法获取版本清单：{exception.Message}";
            _downloadResultsStatus.Foreground = (Brush)FindResource("BrushDanger");
        }
    }

    private FrameworkElement BuildGameVersionRow(MinecraftVersionEntry version, bool compact)
    {
        var grid = new Grid { Height = 42, Focusable = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(BlockIcon(GameVersionCategory(version), 24));
        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(TextSingle(version.Id, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        info.Children.Add(TextSingle($"  ·  {GameVersionCategoryName(version)} · {version.ReleaseTime.LocalDateTime:yyyy-MM-dd}", 12, FontWeights.Normal, "BrushTextSecondary"));
        Grid.SetColumn(info, 1); grid.Children.Add(info);
        var install = TextSingle("安装 ›", 12, FontWeights.SemiBold, "BrushOrange700", new Thickness(8, 0, 4, 0)); Grid.SetColumn(install, 2); grid.Children.Add(install);
        var border = new Border
        {
            Child = grid,
            Background = (Brush)FindResource("BrushCream50"),
            BorderBrush = (Brush)FindResource("BrushCream200"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 0, 10, 0),
            Margin = compact ? new Thickness(4) : new Thickness(0, 0, 0, 6),
            Cursor = Cursors.Hand,
            Focusable = true
        };
        border.MouseEnter += (_, _) => { border.Background = (Brush)FindResource("BrushOrange100"); border.BorderBrush = (Brush)FindResource("BrushOrange300"); };
        border.MouseLeave += (_, _) => { border.Background = (Brush)FindResource("BrushCream50"); border.BorderBrush = (Brush)FindResource("BrushCream200"); };
        border.MouseLeftButtonUp += (_, _) => OpenGameVersionInstall(version);
        border.KeyDown += (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space) { args.Handled = true; OpenGameVersionInstall(version); }
        };
        System.Windows.Automation.AutomationProperties.SetName(border, $"{version.Id}，{GameVersionCategoryName(version)}，安装");
        border.Height = 44;
        return border;
    }

    private static int GameVersionCategory(MinecraftVersionEntry entry)
    {
        if (entry.Id.Contains("3D Shareware", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("20w14∞", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("20w14infinite", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("23w13a_or_b", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("22w13oneBlockAtATime", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("24w14potato", StringComparison.OrdinalIgnoreCase)
            || entry.Id.Contains("25w14craftmine", StringComparison.OrdinalIgnoreCase)
            || entry.ReleaseTime.Month == 4 && entry.ReleaseTime.Day == 1) return 3;
        return entry.Type switch { "release" => 0, "snapshot" => 1, "old_beta" or "old_alpha" => 2, _ => 3 };
    }
    private static string GameVersionCategoryName(MinecraftVersionEntry entry) => GameVersionCategory(entry) switch { 0 => "正式版", 1 => "预览版", 2 => "远古版", _ => "愚人节版" };

    private static InstanceVersionKind GameVersionCategoryToKind(int category) => category switch
    {
        1 => InstanceVersionKind.Snapshot,
        2 => InstanceVersionKind.Old,
        3 => InstanceVersionKind.AprilFools,
        _ => InstanceVersionKind.Release
    };

    private string ResolveInstallHeroAsset(MinecraftVersionEntry version)
    {
        if (!string.IsNullOrWhiteSpace(_gameVersionInstallLoader))
            return InstanceIconAssets.AssetForLoader(_gameVersionInstallLoader);
        if (_gameVersionInstallOptiFine) return "GrassPath.png";
        return InstanceIconAssets.AssetForVersionKind(GameVersionCategoryToKind(GameVersionCategory(version)));
    }

    private void OpenGameVersionInstall(MinecraftVersionEntry version)
    {
        _gameVersionInstallSelection = version;
        _gameVersionInstallLoader = null;
        _gameVersionInstallLoaderVersion = null;
        _gameVersionInstallOptiFine = false;
        ResetOptiFineInstallSelection();
        _gameVersionInstallNameEdited = false;
        _gameVersionInstallInstanceName = version.Id;
        _downloadSubpageReturnState = new DownloadSubpageReturnState(LauncherPage.Downloads, "游戏", GetCurrentScrollOffset(), version.Id, null);
        _ = NavigateAsync(LauncherPage.GameVersionInstall);
    }

    private GameFolder? DefaultGameFolder()
    {
        return _downloadGameFolders.FirstOrDefault(folder => folder.IsAvailable
                   && string.Equals(folder.Path, InstanceCatalog.DefaultGameFolderPath, StringComparison.OrdinalIgnoreCase))
               ?? _downloadGameFolders.FirstOrDefault(folder => folder.IsAvailable);
    }

    private GameFolder? SelectGameFolderForInstall(string title)
    {
        var folders = _services.InstanceCatalog.GetGameFolders().Where(folder => folder.IsAvailable).ToArray();
        if (folders.Length == 0)
        {
            ShowChocoMessage("需要游戏文件夹", "先在实例页添加一个游戏文件夹，再开始安装。");
            return null;
        }

        if (folders.Length == 1) return folders[0];

        var current = _services.InstanceCatalog.ResolveCurrentInstance(_downloadInstances);
        var defaultIndex = current is null
            ? 0
            : Math.Max(0, Array.FindIndex(folders, folder => folder.Id == current.FolderId));

        var stack = new StackPanel();
        stack.Children.Add(TextMulti(title, 20, FontWeights.SemiBold, "BrushTextPrimary"));
        stack.Children.Add(TextMulti("新实例和加载器会安装到选中的游戏文件夹。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 12)));
        var picker = new ComboBox
        {
            ItemsSource = folders,
            ItemTemplate = (DataTemplate)FindResource("GameFolderOptionTemplate"),
            SelectedIndex = defaultIndex,
            Style = (Style)FindResource("ChocoComboBox"),
            ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"),
            Height = 40
        };
        stack.Children.Add(picker);
        var dialog = CreateChocoDialogShell(title, 500, stack);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        footer.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false));
        var ok = ActionButton("继续", "PrimaryButton", (_, _) => { dialog.Tag = picker.SelectedItem; dialog.DialogResult = true; }, new Thickness(8, 0, 0, 0));
        footer.Children.Add(ok);
        stack.Children.Add(footer);
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) dialog.DialogResult = false;
            else if (args.Key == Key.Enter) ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        return ShowChocoModal(dialog) == true ? dialog.Tag as GameFolder : null;
    }

    private MinecraftInstance? SelectedDownloadInstance()
    {
        var current = _services.InstanceCatalog.ResolveCurrentInstance(_downloadInstances);
        return current is { IsBroken: false } && Directory.Exists(current.Path) ? current : null;
    }

}
