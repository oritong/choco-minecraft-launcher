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
    private UIElement BuildInstanceLibraryPage(IReadOnlyList<MinecraftInstance> instances)
    {
        var library = _services.InstanceCatalog.Library;
        var selectedFolder = _instanceLibrarySelectedFolder;
        var showFavorites = _instanceLibraryShowFavorites;
        var query = _instanceLibraryQuery;

        // A removed source can no longer be selected after a refresh. Keep the
        // rest of the page state intact while falling back to the aggregate view.
        if (selectedFolder is not null && library.Folders.All(folder => folder.Id != selectedFolder.Value))
        {
            selectedFolder = null;
            _instanceLibrarySelectedFolder = null;
        }

        var root = new Grid { Margin = new Thickness(24, 20, 24, 24) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sourceCard = new Border
        {
            Background = (Brush)FindResource("BrushCream50"),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("ShadowCard"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 20, 0),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var sourceLayout = new Grid();
        sourceLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sourceLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sourceLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sourceLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var sourceHeading = new Grid { Margin = new Thickness(4, 2, 4, 12) };
        sourceHeading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sourceHeading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sourceHeading.Children.Add(TextSingle("实例来源", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        var addFolderButton = ActionButton("+", "PrimaryButton", async (_, _) => await AddGameFoldersFromDialogAsync());
        addFolderButton.Width = 32;
        addFolderButton.Height = 32;
        addFolderButton.Padding = new Thickness(0);
        addFolderButton.ToolTip = "添加游戏文件夹";
        Grid.SetColumn(addFolderButton, 1);
        sourceHeading.Children.Add(addFolderButton);
        sourceLayout.Children.Add(sourceHeading);

        var sourceHint = TextSingle("选择一个来源查看其中的实例", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(4, 0, 4, 8));
        Grid.SetRow(sourceHint, 1);
        sourceLayout.Children.Add(sourceHint);

        var sourceScroll = ScrollFactories.ChocoNested(new StackPanel(), double.MaxValue, 0);
        var sourceList = new StackPanel();
        sourceScroll.Content = sourceList;
        Grid.SetRow(sourceScroll, 2);
        sourceLayout.Children.Add(sourceScroll);

        var sourceFooter = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var footerHint = TextSingle("Choco 只保存来源路径和显示设置，不会删除磁盘文件。", 12, FontWeights.Normal, "BrushTextTertiary");
        sourceFooter.Children.Add(footerHint);
        Grid.SetRow(sourceFooter, 3);
        sourceLayout.Children.Add(sourceFooter);
        sourceCard.Child = sourceLayout;
        Grid.SetColumn(sourceCard, 0);
        root.Children.Add(sourceCard);

        var main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(main, 1);
        root.Children.Add(main);

        var heading = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headingText = new StackPanel();
        headingText.Children.Add(TextSingle("全部实例", 20, FontWeights.SemiBold, "BrushTextPrimary"));
        headingText.Children.Add(TextSingle("从已添加的游戏文件夹中扫描版本实例", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        heading.Children.Add(headingText);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toolbar.Children.Add(ActionButton("添加文件夹", "PrimaryButton", async (_, _) => await AddGameFoldersFromDialogAsync()));
        toolbar.Children.Add(ActionButton("刷新", "SecondaryButton", async (_, _) =>
        {
            try
            {
                var refreshed = await _services.InstanceCatalog.RefreshAsync();
                PageHost.Content = BuildInstanceLibraryPage(refreshed);
                ShowToast("实例来源已刷新");
            }
            catch (Exception exception)
            {
                ShowChocoMessage("刷新失败", exception.Message);
            }
        }, new Thickness(8, 0, 0, 0)));
        Grid.SetColumn(toolbar, 1);
        heading.Children.Add(toolbar);
        main.Children.Add(heading);

        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 140 });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var search = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Text = query,
            Tag = "搜索实例、版本或加载器",
            ToolTip = "按名称、版本、加载器或来源文件夹搜索"
        };
        search.Loaded += (_, _) =>
        {
            if (_focusInstanceSearchOnLoad)
            {
                _focusInstanceSearchOnLoad = false;
                search.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => search.Focus());
            }
        };
        filterRow.Children.Add(search);
        var sortCombo = new ComboBox
        {
            Width = 164,
            Height = 40,
            ItemsSource = InstanceSortOptions.All,
            SelectedValuePath = "Field",
            SelectedValue = _instanceSortField,
            ItemTemplate = (DataTemplate)FindResource("SortOptionTemplate"),
            ItemContainerStyle = (Style)FindResource("SortComboBoxItem"),
            Style = (Style)FindResource("ChocoComboBox"),
            ToolTip = "选择实例列表的排序方式"
        };
        System.Windows.Automation.AutomationProperties.SetName(sortCombo, "实例排序方式");
        KeyboardNavigation.SetTabIndex(sortCombo, 1);
        var directionButton = new Button
        {
            Width = 40,
            Height = 40,
            Style = (Style)FindResource("SortDirectionButton"),
            Margin = new Thickness(8, 0, 0, 0)
        };
        KeyboardNavigation.SetTabIndex(directionButton, 2);
        var sortToolbar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 12, 0) };
        sortToolbar.Children.Add(sortCombo);
        sortToolbar.Children.Add(directionButton);
        Grid.SetColumn(sortToolbar, 1);
        filterRow.Children.Add(sortToolbar);
        TextBlock? favoriteCountText = null;
        var countText = TextMulti(string.Empty, 13, FontWeights.Normal, "BrushTextSecondary");
        countText.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(countText, 2);
        filterRow.Children.Add(countText);
        Grid.SetRow(filterRow, 1);
        main.Children.Add(filterRow);

        var restoreScrollOffset = _instanceLibraryScrollOffset;
        ScrollViewer? instanceScroll = null;
        var instanceList = new ListBox
        {
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        instanceList.SetValue(ScrollViewer.CanContentScrollProperty, true);
        instanceList.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        instanceList.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        instanceList.SetValue(VirtualizingPanel.IsVirtualizingProperty, true);
        instanceList.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        instanceList.SetValue(VirtualizingPanel.ScrollUnitProperty, ScrollUnit.Pixel);
        var emptyState = new ContentControl { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        var instanceTemplate = new DataTemplate(typeof(MinecraftInstance));
        var hostFactory = new FrameworkElementFactory(typeof(InstanceRowPresenter), "RowHost");
        hostFactory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is InstanceRowPresenter host)
            {
                host.RowFactory = instance => BuildInstanceRow(instance, RenderInstances);
                host.RefreshRow();
            }
        }));
        instanceTemplate.VisualTree = hostFactory;
        instanceList.ItemTemplate = instanceTemplate;
        var instanceViewport = new Grid { ClipToBounds = true };
        instanceViewport.Children.Add(instanceList);
        instanceViewport.Children.Add(emptyState);
        Grid.SetRow(instanceViewport, 2);
        main.Children.Add(instanceViewport);
        KeyboardNavigation.SetTabIndex(instanceList, 3);
        instanceList.Loaded += (_, _) =>
        {
            instanceScroll ??= FindDescendant<ScrollViewer>(instanceList);
            if (instanceScroll is null) return;
            instanceScroll.ScrollChanged -= OnInstanceListScrollChanged;
            instanceScroll.ScrollChanged += OnInstanceListScrollChanged;
            if (restoreScrollOffset <= 0) return;
            instanceScroll.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                instanceScroll.ScrollToVerticalOffset(Math.Min(restoreScrollOffset, instanceScroll.ScrollableHeight));
            }));
        };
        void OnInstanceListScrollChanged(object sender, ScrollChangedEventArgs args) => _instanceLibraryScrollOffset = args.VerticalOffset;
        search.TextChanged += (_, _) =>
        {
            query = search.Text.Trim();
            _instanceLibraryQuery = query;
            RenderInstances();
        };

        string SortFieldLabel()
        {
            var label = InstanceSortOptions.For(_instanceSortField).Label;
            return label.Replace("（默认）", string.Empty, StringComparison.Ordinal);
        }

        void UpdateSortUi()
        {
            var ascending = !_instanceSortDescending;
            directionButton.Content = ChocoIcons.Create(ascending ? ChocoIcons.ArrowUp : ChocoIcons.ArrowDown, 16, 1.6, (Brush)FindResource("BrushCocoa600"));
            var direction = ascending ? "升序" : "降序";
            var nextDirection = ascending ? "降序" : "升序";
            var tooltip = _instanceSortField == InstanceSortField.Loader
                ? $"当前按加载器分组，同组内版本{direction}；点击改为同组内版本{nextDirection}"
                : $"当前按{SortFieldLabel()}{direction}，点击改为{nextDirection}";
            directionButton.ToolTip = tooltip;
            System.Windows.Automation.AutomationProperties.SetName(directionButton, tooltip);
        }

        sortCombo.SelectionChanged += (_, _) =>
        {
            if (sortCombo.SelectedItem is not InstanceSortOption option) return;
            _instanceSortField = option.Field;
            _instanceSortDescending = option.DefaultDescending;
            UpdateSortUi();
            _instanceLibraryScrollOffset = 0;
            instanceScroll?.ScrollToTop();
            RenderInstances();
        };
        directionButton.Click += (_, _) =>
        {
            _instanceSortDescending = !_instanceSortDescending;
            UpdateSortUi();
            _instanceLibraryScrollOffset = 0;
            instanceScroll?.ScrollToTop();
            RenderInstances();
        };
        UpdateSortUi();

        var filters = new List<(Button Button, object Key, TextBlock Title)>();
        Button CreateSourceButton(string label, int itemCount, out TextBlock countLabel, Action click)
        {
            var button = new Button
            {
                Style = (Style)FindResource("SidebarFilterButton"),
                ToolTip = label
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titleBlock = TextMulti(label, 13, FontWeights.Medium, "BrushTextPrimary");
            grid.Children.Add(titleBlock);
            countLabel = TextMulti(itemCount.ToString(), 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(8, 0, 0, 0));
            Grid.SetColumn(countLabel, 1);
            grid.Children.Add(countLabel);
            button.Content = grid;
            button.Click += (_, _) => click();
            filters.Add((button, label, titleBlock));
            return button;
        }

        void UpdateSourceVisuals()
        {
            foreach (var (button, key, titleBlock) in filters)
            {
                var active = (showFavorites && Equals(key, "favorites"))
                    || (!showFavorites && selectedFolder is null && Equals(key, "all"))
                    || (!showFavorites && selectedFolder is not null && Equals(key, selectedFolder));
                button.Tag = active ? "Selected" : null;
                titleBlock.Foreground = (Brush)FindResource(active ? "BrushOrange700" : "BrushTextPrimary");
                titleBlock.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
            }
        }

        void AddSourceButton(Button button, object key)
        {
            var index = filters.FindIndex(item => ReferenceEquals(item.Button, button));
            if (index >= 0) filters[index] = (button, key, filters[index].Title);
            sourceList.Children.Add(button);
        }

        var allButton = CreateSourceButton("全部实例", instances.Count, out _, () =>
        {
            showFavorites = false;
            selectedFolder = null;
            _instanceLibraryShowFavorites = showFavorites;
            _instanceLibrarySelectedFolder = selectedFolder;
            UpdateSourceVisuals();
            RenderInstances();
        });
        AddSourceButton(allButton, "all");
        var favoriteCount = instances.Count(instance => _services.InstanceCatalog.IsFavorite(instance));
        var favoritesButton = CreateSourceButton("收藏夹", favoriteCount, out favoriteCountText, () =>
        {
            showFavorites = true;
            selectedFolder = null;
            _instanceLibraryShowFavorites = showFavorites;
            _instanceLibrarySelectedFolder = selectedFolder;
            UpdateSourceVisuals();
            RenderInstances();
        });
        AddSourceButton(favoritesButton, "favorites");
        sourceList.Children.Add(TextSingle("游戏文件夹", 12, FontWeights.SemiBold, "BrushTextTertiary", new Thickness(8, 12, 8, 8)));

        foreach (var folder in _services.InstanceCatalog.GetGameFolders())
        {
            var folderCount = instances.Count(instance => instance.FolderId == folder.Id);
            var folderLabel = folder.IsAvailable ? folder.DisplayName : $"{folder.DisplayName}（失联）";
            var folderButton = CreateSourceButton(folderLabel, folderCount, out _, () =>
            {
                showFavorites = false;
                selectedFolder = folder.Id;
                _instanceLibraryShowFavorites = showFavorites;
                _instanceLibrarySelectedFolder = selectedFolder;
                UpdateSourceVisuals();
                RenderInstances();
            });
            folderButton.ToolTip = folder.IsAvailable ? folder.Path : $"文件夹失联：{folder.Path}";
            AddSourceButton(folderButton, folder.Id);
            var folderMenu = new ContextMenu();
            var rescanFolder = new MenuItem { Header = "重新扫描" };
            rescanFolder.Click += async (_, _) =>
            {
                PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
                ShowToast("来源已重新扫描");
            };
            folderMenu.Items.Add(rescanFolder);
            var openFolder = new MenuItem { Header = "在资源管理器中打开", IsEnabled = folder.IsAvailable };
            openFolder.Click += (_, _) =>
            {
                if (folder.IsAvailable) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder.Path}\"") { UseShellExecute = true });
            };
            folderMenu.Items.Add(openFolder);
            var copyPath = new MenuItem { Header = "复制路径" };
            copyPath.Click += (_, _) => Clipboard.SetText(folder.Path);
            folderMenu.Items.Add(copyPath);
            if (!InstanceCatalog.IsDefaultGameFolderPath(folder.Path))
            {
            var renameFolder = new MenuItem { Header = "重命名来源" };
            renameFolder.Click += async (_, _) =>
            {
                var name = ShowNamePrompt("重命名游戏文件夹", folder.DisplayName);
                if (name is null) return;
                try
                {
                    await _services.InstanceCatalog.RenameFolderAsync(folder.Id, name);
                    PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
                }
                catch (Exception exception)
                {
                    ShowChocoMessage("无法重命名", exception.Message);
                }
            };
            folderMenu.Items.Add(renameFolder);
            var removeFolder = new MenuItem { Header = "移出实例库" };
            removeFolder.Click += async (_, _) =>
            {
                if (!ShowChocoConfirm("移出实例库", $"要将“{folder.DisplayName}”移出实例库吗？磁盘文件不会被删除。")) return;
                await _services.InstanceCatalog.RemoveFolderAsync(folder.Id);
                PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
                ShowToast("来源已移出实例库");
            };
            folderMenu.Items.Add(removeFolder);
            }
            folderButton.ContextMenu = folderMenu;
        }

        if (library.LegacyProfiles.Count > 0)
        {
            sourceList.Children.Add(TextSingle("旧版条目", 12, FontWeights.SemiBold, "BrushTextTertiary", new Thickness(8, 16, 8, 8)));
            foreach (var legacy in library.LegacyProfiles.OrderBy(item => item.CreatedAt))
            {
                var legacyRow = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
                    Padding = new Thickness(8, 8, 8, 8),
                    Margin = new Thickness(0, 0, 0, 3)
                };
                var legacyGrid = new Grid();
                legacyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                legacyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var legacyText = new StackPanel();
                legacyText.Children.Add(TextMulti(legacy.Name, 12, FontWeights.Medium, "BrushTextPrimary"));
                legacyText.Children.Add(TextSingle("旧版 · 无游戏文件夹", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 0)));
                legacyGrid.Children.Add(legacyText);
                var legacyMenuButton = ChocoIconButton.Create(ChocoIcons.MoreDots(14), "更多操作", (_, args) =>
                {
                    args.Handled = true;
                    if (args.Source is Button btn && btn.ContextMenu is { } cm)
                    {
                        cm.PlacementTarget = btn;
                        cm.IsOpen = true;
                    }
                });
                var legacyMenu = new ContextMenu();
                var renameLegacy = new MenuItem { Header = "重命名" };
                renameLegacy.Click += async (_, _) =>
                {
                    var name = ShowNamePrompt("重命名旧版条目", legacy.Name);
                    if (name is null) return;
                    await _services.InstanceCatalog.RenameLegacyProfileAsync(legacy.Id, name);
                    PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
                };
                legacyMenu.Items.Add(renameLegacy);
                var deleteLegacy = new MenuItem { Header = "删除条目" };
                deleteLegacy.Click += async (_, _) =>
                {
                    if (!ShowChocoConfirm("删除旧版条目", $"删除旧版条目“{legacy.Name}”吗？不会影响磁盘文件。")) return;
                    await _services.InstanceCatalog.RemoveLegacyProfileAsync(legacy.Id);
                    PageHost.Content = BuildInstanceLibraryPage(await _services.InstanceCatalog.RefreshAsync());
                };
                legacyMenu.Items.Add(deleteLegacy);
                legacyMenuButton.ContextMenu = legacyMenu;
                Grid.SetColumn(legacyMenuButton, 1);
                legacyGrid.Children.Add(legacyMenuButton);
                legacyRow.Child = legacyGrid;
                sourceList.Children.Add(legacyRow);
            }
        }

        void RenderInstances()
        {
            if (favoriteCountText is not null)
                favoriteCountText.Text = instances.Count(instance => _services.InstanceCatalog.IsFavorite(instance)).ToString();
            var filtered = instances.AsEnumerable();
            if (showFavorites)
            {
                filtered = filtered.Where(instance => _services.InstanceCatalog.IsFavorite(instance));
            }
            else if (selectedFolder is not null)
            {
                filtered = filtered.Where(instance => instance.FolderId == selectedFolder.Value);
            }

            if (query.Length > 0)
            {
                filtered = filtered.Where(instance =>
                    _services.InstanceCatalog.GetDisplayName(instance).Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || instance.VersionFolderName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || (instance.MinecraftVersion?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)
                    || instance.Loader.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || instance.FolderName.Contains(query, StringComparison.CurrentCultureIgnoreCase));
            }

            var visible = InstanceSorter.Sort(
                filtered,
                _instanceSortField,
                _instanceSortDescending,
                instance => _services.InstanceCatalog.GetDisplayName(instance),
                instance => _services.InstanceCatalog.GetLastLaunchedAt(instance),
                instance => library.Folders.FirstOrDefault(folder => folder.Id == instance.FolderId)?.SortOrder ?? int.MaxValue).ToArray();
            headingText.Children.Clear();
            var title = showFavorites ? "收藏夹" : selectedFolder is null ? "全部实例" : library.Folders.FirstOrDefault(folder => folder.Id == selectedFolder)?.DisplayName ?? "实例";
            headingText.Children.Add(TextSingle(title, 24, FontWeights.SemiBold, "BrushTextPrimary"));
            headingText.Children.Add(TextMulti(query.Length == 0 ? "从已添加的游戏文件夹中扫描版本实例" : $"搜索“{query}”的结果", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
            countText.Text = $"{visible.Length} 个实例";
            if (visible.Length == 0)
            {
                var emptyTitle = instances.Count == 0 ? "还没有实例" : "没有找到相关实例";
                var emptyDescription = instances.Count == 0 ? "添加一个包含 versions 文件夹的游戏目录，Choco 会自动扫描其中的版本。" : "试试其他关键词，或切换左侧的实例来源。";
                emptyState.Content = EmptyCard(emptyTitle, emptyDescription, instances.Count == 0 ? "添加游戏文件夹" : null, instances.Count == 0 ? async (_, _) => await AddGameFoldersFromDialogAsync() : null);
                emptyState.Visibility = Visibility.Visible;
                instanceList.ItemsSource = null;
            }
            else
            {
                emptyState.Content = null;
                emptyState.Visibility = Visibility.Collapsed;
                instanceList.ItemsSource = visible;
            }
        }

        UpdateSourceVisuals();
        RenderInstances();
        return root;
    }

}
