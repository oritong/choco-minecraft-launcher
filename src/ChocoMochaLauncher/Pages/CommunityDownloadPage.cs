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
    private async Task ShowCommunityTabAsync(CommunityResourceType type, int renderGeneration)
    {
        if (_downloadResults is null || _downloadResultsStatus is null) return;
        _downloadCommunityType = type;
        _downloadResultsStatus.Text = "正在获取热门推荐…";
        var filter = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var first = new Grid();
        first.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        first.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        first.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _downloadCommunitySearch = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Tag = $"搜索{CommunityTypeName(type)}、作者或英文名…", Height = 38 };
        first.Children.Add(_downloadCommunitySearch);
        _downloadSourceFilter = new ComboBox { ItemsSource = new[] { "全部来源", "CurseForge", "Modrinth" }, SelectedIndex = 0, Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(_downloadSourceFilter, 1); first.Children.Add(_downloadSourceFilter);
        var search = ActionButton("搜索", "PrimaryButton", async (_, _) => await SearchCommunityAsync(renderGeneration), new Thickness(8, 0, 0, 0));
        search.Height = 38;
        Grid.SetColumn(search, 2); first.Children.Add(search);
        filter.Children.Add(first);
        var second = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        second.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
        second.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
        second.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        second.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _downloadMinecraftFilter = new ComboBox
        {
            ItemsSource = new[] { new CommunityVersionOption("全部版本", null, true) },
            ItemTemplate = (DataTemplate)FindResource("CommunityVersionOptionTemplate"),
            SelectedIndex = 0,
            Style = (Style)FindResource("ChocoComboBox"),
            ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"),
            Height = 38
        };
        Grid.SetColumn(_downloadMinecraftFilter, 0); second.Children.Add(_downloadMinecraftFilter);
        _downloadLoaderFilter = new ComboBox { ItemsSource = new[] { "全部加载器", "Forge", "NeoForge", "Fabric", "Quilt", "LiteLoader" }, SelectedIndex = 0, Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(8, 0, 0, 0), Visibility = type == CommunityResourceType.Mod ? Visibility.Visible : Visibility.Collapsed };
        Grid.SetColumn(_downloadLoaderFilter, 1); second.Children.Add(_downloadLoaderFilter);
        _downloadCategoryFilter = new ComboBox { Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(type == CommunityResourceType.Mod ? 8 : 0, 0, 0, 0) };
        _downloadCategoryFilter.Items.Add(new CommunityCategory("", "全部类型", null, null));
        foreach (var category in CommunityCategoryCatalog.For(type)) _downloadCategoryFilter.Items.Add(category);
        _downloadCategoryFilter.ItemTemplate = (DataTemplate)FindResource("CommunityCategoryTemplate");
        _downloadCategoryFilter.SelectedIndex = 0;
        Grid.SetColumn(_downloadCategoryFilter, type == CommunityResourceType.Mod ? 2 : 1);
        if (type != CommunityResourceType.Mod) Grid.SetColumnSpan(_downloadCategoryFilter, 2);
        second.Children.Add(_downloadCategoryFilter);
        var resetFilters = ActionButton("重置", "SecondaryButton", async (_, _) => { ResetCommunityFiltersToCurrentInstance(); await SearchCommunityAsync(renderGeneration); }, new Thickness(8, 0, 0, 0));
        resetFilters.Height = 38;
        Grid.SetColumn(resetFilters, 3); second.Children.Add(resetFilters);
        filter.Children.Add(second);
        if (type != CommunityResourceType.Modpack) filter.Children.Add(BuildCommunityTargetChip());
        _downloadResults.Children.Add(filter);
        _communityResultRows = new StackPanel(); _downloadResults.Children.Add(_communityResultRows);
        try
        {
            var versions = await _services.VersionCatalog.GetVersionsAsync(DefaultGameFolder()?.Path);
            if (!IsCurrentDownloadRender(renderGeneration, CommunityTypeName(type))) return;
            var currentVersion = type == CommunityResourceType.Modpack ? null : SelectedDownloadInstance()?.MinecraftVersion;
            var optionIds = versions.Where(item => item.Type == "release").Select(item => item.Id).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(item => item, NaturalVersionComparer.Instance).ToList();
            foreach (var common in new[] { "26.3", "26.1", "1.21.11", "1.21.8", "1.21.4", "1.21.1", "1.20.1", "1.19.2", "1.18.2", "1.16.5", "1.12.2", "1.7.10" })
                if (versions.Any(item => item.Type == "release" && item.Id.Equals(common, StringComparison.OrdinalIgnoreCase)) && !optionIds.Contains(common, StringComparer.OrdinalIgnoreCase)) optionIds.Insert(0, common);
            if (!string.IsNullOrWhiteSpace(currentVersion) && !optionIds.Contains(currentVersion, StringComparer.OrdinalIgnoreCase)) optionIds.Insert(0, currentVersion);
            var options = new List<CommunityVersionOption> { new("全部版本", null, true) };
            if (!string.IsNullOrWhiteSpace(currentVersion)) options.Add(new CommunityVersionOption(currentVersion + "（当前实例）", currentVersion));
            options.AddRange(optionIds.Where(item => !string.Equals(item, currentVersion, StringComparison.OrdinalIgnoreCase)).Select(item => new CommunityVersionOption(item, item)));
            _downloadMinecraftFilter.ItemsSource = options;
            _downloadMinecraftFilter.ItemTemplate = (DataTemplate)FindResource("CommunityVersionOptionTemplate");
            _downloadMinecraftFilter.SelectedItem = options.FirstOrDefault(item => string.Equals(item.VersionId, currentVersion, StringComparison.OrdinalIgnoreCase)) ?? options[0];
        }
        catch
        {
            if (!IsCurrentDownloadRender(renderGeneration, CommunityTypeName(type))) return;
            _downloadMinecraftFilter.ItemsSource = new[] { new CommunityVersionOption("全部版本", null, true) };
            _downloadMinecraftFilter.ItemTemplate = (DataTemplate)FindResource("CommunityVersionOptionTemplate");
            _downloadMinecraftFilter.SelectedIndex = 0;
        }
        if (!IsCurrentDownloadRender(renderGeneration, CommunityTypeName(type))) return;
        _downloadLoaderFilter.SelectedItem = CommunityLoaderFilterValue(SelectedDownloadInstance()?.Loader);
        if (type == CommunityResourceType.DataPack)
        {
            var worlds = SelectedDownloadInstance() is { } instance ? CommunityResourceInstaller.FindWorlds(instance.Path) : [];
            _downloadWorldPicker = new ComboBox
            {
                ItemsSource = worlds,
                SelectedIndex = -1,
                Style = (Style)FindResource("ChocoComboBox"),
                ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"),
                Height = 38,
                Margin = new Thickness(0, 0, 0, 8),
                Tag = "world-picker"
            };
            ComboBoxPlaceholder.SetText(_downloadWorldPicker, worlds.Count == 0 ? "未发现可用存档（请先进入游戏创建存档，或使用仅下载）" : "选择要安装数据包的目标存档…");
            _downloadResults.Children.Add(_downloadWorldPicker);
            if (worlds.Count == 0) _downloadResultsStatus.Text = "未发现存档。可以搜索并仅下载数据包；安装需要先选择已有存档。";
        }
        else _downloadWorldPicker = null;
        _communitySearchOffset = 0;
        _downloadCommunitySearch.KeyDown += async (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; _communitySearchOffset = 0; await SearchCommunityAsync(renderGeneration); } };
        _downloadSourceFilter.SelectionChanged += async (_, _) => { _communitySearchOffset = 0; await SearchCommunityAsync(renderGeneration); };
        _downloadMinecraftFilter.SelectionChanged += async (_, _) => { _communitySearchOffset = 0; await SearchCommunityAsync(renderGeneration); };
        _downloadLoaderFilter.SelectionChanged += async (_, _) => { _communitySearchOffset = 0; await SearchCommunityAsync(renderGeneration); };
        _downloadCategoryFilter.SelectionChanged += async (_, _) => { _communitySearchOffset = 0; await SearchCommunityAsync(renderGeneration); };
        await SearchCommunityAsync(renderGeneration);
    }

    private FrameworkElement BuildCommunityTargetChip()
    {
        var current = SelectedDownloadInstance();
        var fullName = current is null ? "未选择当前实例" : _services.InstanceCatalog.GetDisplayName(current);
        var label = "安装目标：" + (current is null ? fullName : MiddleEllipsis(fullName, 18)) + (current is null ? " · 点击选择" : " · 更换");
        var button = new Button
        {
            Content = label,
            Style = (Style)FindResource("SecondaryButton"),
            Height = 30,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(0, 8, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = (Brush)FindResource("BrushCream200"),
            BorderBrush = (Brush)FindResource("BrushCream300"),
            Foreground = (Brush)FindResource("BrushCocoa700"),
            ToolTip = current is null ? "前往实例页选择当前实例" : fullName
        };
        button.SetValue(Type.RoleProperty, TypeRole.Caption);
        button.Click += (_, _) => _ = NavigateAsync(LauncherPage.Instances);
        return button;
    }

    private static string MiddleEllipsis(string value, int limit)
    {
        if (value.Length <= limit) return value;
        var left = (limit - 1) / 2;
        var right = limit - left - 1;
        return value[..left] + "…" + value[^right..];
    }

    private FrameworkElement BuildCommunityProjectRow(CommunityProjectCard project)
    {
        var button = new Button
        {
            Style = (Style)FindResource("ChocoButton"),
            MinHeight = 82,
            Padding = new Thickness(10, 10, 10, 10),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = project.Title,
            Focusable = true
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var placeholder = PixelMark(50);
        var image = new Image { Width = 50, Height = 50, Stretch = Stretch.Uniform, Opacity = 0 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var iconHost = new Grid { Width = 50, Height = 50, Background = (Brush)FindResource("BrushCream100"), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        iconHost.Children.Add(placeholder);
        iconHost.Children.Add(image);
        image.ImageFailed += (_, _) => { image.Visibility = Visibility.Collapsed; placeholder.Visibility = Visibility.Visible; };
        _ = LoadCommunityIconAsync(project.IconUrl, image, placeholder, 100);
        // 图标必须跨越四个内容行。若把 50×50 图标放在首行里，
        // Grid/Button 的内容裁剪会只留下中间一条，表现为“图标被裁掉一半”。
        var iconBorder = new Border { Width = 50, Height = 50, CornerRadius = new CornerRadius(10), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = iconHost };
        Grid.SetRowSpan(iconBorder, 4);
        Grid.SetColumn(iconBorder, 0);
        grid.Children.Add(iconBorder);
        var titleRow = new Grid();
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = project.TranslatedTitle is null ? project.Title : $"{project.TranslatedTitle} | {project.Title}";
        var titleText = TextSingle(title, 14, FontWeights.SemiBold, "BrushTextPrimary");
        titleRow.Children.Add(titleText);
        var sources = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        if (project.Sources.HasFlag(CommunitySource.CurseForge)) sources.Children.Add(BadgeControls.Custom("CF", "BrushOrange100", "BrushOrange700", new Thickness(0, 0, 4, 0)));
        if (project.Sources.HasFlag(CommunitySource.Modrinth)) sources.Children.Add(BadgeControls.Custom("MR", "BrushCream200", "BrushCocoa600"));
        Grid.SetColumn(sources, 1); titleRow.Children.Add(sources);
        Grid.SetColumn(titleRow, 1); grid.Children.Add(titleRow);
        var categoryRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var category in project.CategoryLabels.Take(2)) categoryRow.Children.Add(BadgeControls.Custom(category, "BrushCream200", "BrushCocoa600", new Thickness(0, 0, 4, 0)));
        if (project.CategoryLabels.Count == 0) categoryRow.Visibility = Visibility.Collapsed;
        Grid.SetRow(categoryRow, 1); Grid.SetColumn(categoryRow, 1); grid.Children.Add(categoryRow);
        var description = TextSingle(project.Description ?? "暂无简介", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0));
        Grid.SetRow(description, 2); Grid.SetColumn(description, 1); grid.Children.Add(description);
        var meta = TextSingle($"{FormatLoaderVersionSummary(project)}  ·  下载 {FormatCommunityDownloads(project.DownloadCount)}  ·  更新 {FormatRelativeTime(project.UpdatedAt)}  ·  {FormatCommunitySources(project.Sources)}", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 0));
        Grid.SetRow(meta, 3); Grid.SetColumn(meta, 1); grid.Children.Add(meta);
        button.Content = grid;
        button.Click += async (_, _) => await OpenCommunityProjectDetailsAsync(project);
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "在浏览器打开", Command = new OpenCommunityProjectCommand(project, false, this) });
        menu.Items.Add(new MenuItem { Header = "复制项目链接", Command = new OpenCommunityProjectCommand(project, true, this) });
        menu.Items.Add(new MenuItem { Header = "仅下载最新文件", Command = new DownloadLatestCommunityFileCommand(project, this) });
        button.ContextMenu = menu;
        System.Windows.Automation.AutomationProperties.SetName(button, title + "，" + string.Join("、", project.CategoryLabels));
        var border = new Border { BorderBrush = (Brush)FindResource("BrushCream200"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 2, 0, 2), Child = button };
        return border;
    }

    private static string FormatLoaderVersionSummary(CommunityProjectCard project)
    {
        var loaders = string.Join(" / ", project.Loaders.Take(2).Select(CanonicalLoaderName));
        var versions = project.GameVersions.OrderBy(item => item, NaturalVersionComparer.Instance).ToArray();
        var versionText = versions.Length == 0 ? "所有版本" : versions.Length == 1 ? versions[0] : $"{versions[^1]}+";
        return string.IsNullOrWhiteSpace(loaders) ? versionText : loaders + " " + versionText;
    }

    private static string CanonicalLoaderName(string value) => value.ToLowerInvariant() switch
    {
        "forge" => "Forge", "neoforge" => "NeoForge", "fabric" => "Fabric", "quilt" => "Quilt", "liteloader" => "LiteLoader", _ => value
    };

    private static string CommunityLoaderFilterValue(string? value) => value?.ToLowerInvariant() switch
    {
        "forge" => "Forge", "neoforge" => "NeoForge", "fabric" => "Fabric", "quilt" => "Quilt", "liteloader" => "LiteLoader", _ => "全部加载器"
    };

    private static string FormatCommunityDownloads(long count)
    {
        if (count >= 100_000_000) return $"{count / 100_000_000d:0.##} 亿";
        if (count >= 10_000) return $"{count / 10_000d:0.#} 万";
        return count.ToString("N0");
    }

    private static string FormatRelativeTime(DateTimeOffset date)
    {
        if (date == DateTimeOffset.MinValue) return "未知";
        var age = DateTimeOffset.Now - date;
        if (age < TimeSpan.FromMinutes(1)) return "刚刚";
        if (age < TimeSpan.FromHours(1)) return $"{Math.Max(1, (int)age.TotalMinutes)} 分钟前";
        if (age < TimeSpan.FromDays(1)) return $"{Math.Max(1, (int)age.TotalHours)} 小时前";
        if (age < TimeSpan.FromDays(30)) return $"{Math.Max(1, (int)age.TotalDays)} 天前";
        if (age < TimeSpan.FromDays(180)) return $"{Math.Max(1, (int)(age.TotalDays / 30))} 个月前";
        return date.LocalDateTime.ToString("yyyy-MM-dd");
    }

    private static string FormatCommunitySources(CommunitySource sources) => sources switch
    {
        CommunitySource.All => "CF + MR", CommunitySource.CurseForge => "CurseForge 镜像", CommunitySource.Modrinth => "Modrinth", _ => "未知来源"
    };

    private Uri CommunityProjectUri(CommunityProjectCard project)
    {
        if (project.ProviderProjectIds.ContainsKey(CommunitySource.CurseForge) && !project.Sources.HasFlag(CommunitySource.Modrinth))
        {
            var cfSlug = project.ProviderSlugs.GetValueOrDefault(CommunitySource.CurseForge) ?? project.ProviderProjectIds[CommunitySource.CurseForge];
            var cfPath = project.Type switch { CommunityResourceType.Modpack => "modpacks/", CommunityResourceType.ResourcePack => "texture-packs/", CommunityResourceType.ShaderPack => "shaders/", CommunityResourceType.DataPack => "data-packs/", _ => "mc-mods/" };
            return new Uri("https://www.curseforge.com/minecraft/" + cfPath + Uri.EscapeDataString(cfSlug));
        }
        var slug = project.ProviderSlugs.GetValueOrDefault(CommunitySource.Modrinth) ?? project.ProviderProjectIds.GetValueOrDefault(CommunitySource.Modrinth);
        var path = project.Type switch { CommunityResourceType.Modpack => "modpack/", CommunityResourceType.ResourcePack => "resourcepack/", CommunityResourceType.ShaderPack => "shader/", CommunityResourceType.DataPack => "datapack/", _ => "mod/" };
        return new Uri("https://modrinth.com/" + path + Uri.EscapeDataString(slug ?? string.Empty));
    }

    private sealed class OpenCommunityProjectCommand(CommunityProjectCard project, bool copy, MainWindow owner) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter)
        {
            var uri = owner.CommunityProjectUri(project);
            if (copy) { Clipboard.SetText(uri.ToString()); owner.ShowToast("项目链接已复制"); }
            else Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
    }

    private sealed class DownloadLatestCommunityFileCommand(CommunityProjectCard project, MainWindow owner) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public async void Execute(object? parameter)
        {
            try
            {
                var source = project.ProviderProjectIds.FirstOrDefault();
                var provider = source.Key == CommunitySource.CurseForge ? "curseforge" : "modrinth";
                var communityProject = new CommunityProject(provider, source.Value, project.Type, project.ProviderSlugs.GetValueOrDefault(source.Key) ?? project.Title,
                    project.Title, project.TranslatedTitle, project.Author ?? "未知作者", project.Description, project.IconUrl, project.DownloadCount, project.UpdatedAt,
                    project.CategoryLabels, project.GameVersions, project.Loaders);
                var files = source.Key == CommunitySource.CurseForge
                    ? await owner._services.CurseForgeCatalog.GetFilesAsync(communityProject, null, null)
                    : await owner._services.ModrinthCatalog.GetFilesAsync(communityProject, null, null);
                if (files.Count == 0) { owner.ShowToast("没有可下载文件"); return; }
                owner.EnqueueCommunityDownload(communityProject, files.OrderByDescending(file => file.PublishedAt).First());
            }
            catch (Exception exception) { owner.ShowChocoMessage("无法下载最新文件", exception.Message); }
        }
    }

    private async Task OpenCommunityProjectDetailsAsync(CommunityProjectCard project)
    {
        _communityProjectDetailsSelection = project;
        _communityProjectDetailsKey = project.StableKey;
        _downloadSubpageReturnState = new DownloadSubpageReturnState(LauncherPage.Downloads, _downloadActiveTab, GetCurrentScrollOffset(), null, project.StableKey);
        await NavigateAsync(LauncherPage.CommunityProjectDetails);
        await LoadCommunityProjectFilesAsync();
    }

    private void ResetCommunityFiltersToCurrentInstance()
    {
        if (_downloadCommunitySearch is not null) _downloadCommunitySearch.Text = string.Empty;
        if (_downloadSourceFilter is not null) _downloadSourceFilter.SelectedIndex = 0;
        if (_downloadCategoryFilter is not null) _downloadCategoryFilter.SelectedIndex = 0;
        var current = SelectedDownloadInstance();
        if (_downloadMinecraftFilter is not null) _downloadMinecraftFilter.SelectedItem = _downloadMinecraftFilter.Items.Cast<object>().OfType<CommunityVersionOption>().FirstOrDefault(option => option.VersionId == current?.MinecraftVersion) ?? _downloadMinecraftFilter.Items.Cast<object>().FirstOrDefault();
        if (_downloadLoaderFilter is not null) _downloadLoaderFilter.SelectedItem = CommunityLoaderFilterValue(current?.Loader);
        _communitySearchOffset = 0;
    }

    private async Task SearchCommunityAsync(int? renderGeneration = null)
    {
        if (_downloadResults is null || _downloadCommunitySearch is null) return;
        var searchGeneration = renderGeneration ?? _downloadTabRenderGeneration;
        var searchType = _downloadCommunityType;
        if (!IsCurrentDownloadRender(searchGeneration, CommunityTypeName(searchType))) return;
        _communitySearchCancellation?.Cancel();
        _communitySearchCancellation = new CancellationTokenSource();
        var searchCancellation = _communitySearchCancellation;
        var searchToken = searchCancellation.Token;
        var skeletonDelay = ShowCommunitySkeletonAfterDelayAsync(searchGeneration, searchToken);
        var type = searchType;
        var query = _downloadCommunitySearch.Text.Trim();
        _downloadResultsStatus!.Text = string.IsNullOrWhiteSpace(query) ? "正在获取热门推荐…" : $"正在搜索 {CommunityTypeName(type)}…";
        try
        {
            var gameVersion = (_downloadMinecraftFilter?.SelectedItem as CommunityVersionOption)?.VersionId;
            var loader = type == CommunityResourceType.Mod ? _downloadLoaderFilter?.SelectedItem as string : null;
            if (loader == "全部加载器") loader = null;
            var source = _downloadSourceFilter?.SelectedItem as string;
            var sources = source switch { "CurseForge" => CommunitySource.CurseForge, "Modrinth" => CommunitySource.Modrinth, _ => CommunitySource.All };
            var category = _downloadCategoryFilter?.SelectedItem as CommunityCategory;
            var request = new CommunitySearchRequest(type, query, gameVersion, loader?.ToLowerInvariant(), category?.Key, sources, string.IsNullOrWhiteSpace(query) ? CommunitySort.Downloads : CommunitySort.Relevance, _communitySearchOffset, 20);
            var page = await _services.CommunitySearch.SearchAsync(request, searchToken);
            searchCancellation.Cancel();
            if (type != _downloadCommunityType || _downloadResults is null
                || !IsCurrentDownloadRender(searchGeneration, CommunityTypeName(type))) return;
            _downloadResultsStatus.Foreground = (Brush)FindResource("BrushTextSecondary");
            _downloadResultsStatus.Text = sources == CommunitySource.All
                ? $"CurseForge {page.SourceTotals.GetValueOrDefault(CommunitySource.CurseForge)} · Modrinth {page.SourceTotals.GetValueOrDefault(CommunitySource.Modrinth)} · {page.Projects.Count} 个结果"
                : $"{(sources == CommunitySource.CurseForge ? "CurseForge" : "Modrinth")} · {page.Projects.Count} 个结果";
            if (page.Errors.Count > 0)
            {
                _downloadResultsStatus.Text += sources == CommunitySource.All && page.SourceTotals.ContainsKey(CommunitySource.Modrinth) && page.Errors.Any(error => error.Source == CommunitySource.CurseForge)
                    ? " · CurseForge 暂时不可用，当前仅显示 Modrinth"
                    : " · " + string.Join("；", page.Errors.Select(error => (error.Source == CommunitySource.CurseForge ? "CurseForge" : "Modrinth") + " 暂时不可用"));
                _downloadResultsStatus.Foreground = (Brush)FindResource("BrushWarning");
            }
            if (_communityResultRows is null) return;
            if (_communitySearchOffset == 0) { _communityResultRows.Children.Clear(); _communityLoadedKeys.Clear(); }
            else if (_communityResultRows.Children.Count > 0 && _communityResultRows.Children[_communityResultRows.Children.Count - 1] is Button more && more.Content as string == "加载更多") _communityResultRows.Children.Remove(more);
            if (page.Errors.Count > 0 && page.Projects.Count == 0 && _communitySearchOffset == 0)
            {
                _communityResultRows.Children.Add(ChocoBanner.Create(BannerTone.Danger, "资源目录暂不可用", "请检查网络或代理设置后重试。",
                    ActionButton("重试", "SecondaryButton", async (_, _) => { _communitySearchOffset = 0; await SearchCommunityAsync(); })));
                return;
            }
            foreach (var project in page.Projects)
                if (_communityLoadedKeys.Add(project.StableKey)) _communityResultRows.Children.Add(BuildCommunityProjectRow(project));
            if (page.Projects.Count == 0 && _communitySearchOffset == 0) _communityResultRows.Children.Add(TextMulti(string.IsNullOrWhiteSpace(query) ? $"暂时没有热门{CommunityTypeName(type)}。" : $"没有找到匹配的{CommunityTypeName(type)}。", 13, FontWeights.Normal, "BrushTextSecondary"));
            if (page.Errors.Count > 0 && _communitySearchOffset > 0)
                _communityResultRows.Children.Add(ActionButton("重试加载更多", "SecondaryButton", async (_, _) => await SearchCommunityAsync(), new Thickness(0, 8, 0, 0)));
            if (page.CanLoadMore) _communityResultRows.Children.Add(ActionButton("加载更多", "SecondaryButton", async (_, _) => { _communitySearchOffset += 20; await SearchCommunityAsync(); }, new Thickness(0, 8, 0, 0)));
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            searchCancellation.Cancel();
            _downloadResultsStatus.Text = $"社区搜索失败：{exception.Message}";
            _downloadResultsStatus.Foreground = (Brush)FindResource("BrushDanger");
            if (_communityResultRows is not null && IsCurrentDownloadRender(searchGeneration, CommunityTypeName(type)))
            {
                _communityResultRows.Children.Clear();
                _communityResultRows.Children.Add(ChocoBanner.Create(BannerTone.Danger, "社区搜索失败", exception.Message,
                    ActionButton("重试", "SecondaryButton", async (_, _) => await SearchCommunityAsync())));
            }
        }
        finally
        {
            searchCancellation.Cancel();
            await skeletonDelay;
        }
    }

    private async Task ShowCommunitySkeletonAfterDelayAsync(int renderGeneration, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(300, cancellationToken);
            await Dispatcher.InvokeAsync(() =>
            {
                if (cancellationToken.IsCancellationRequested || _communityResultRows is null
                    || !IsCurrentDownloadRender(renderGeneration, CommunityTypeName(_downloadCommunityType))) return;
                _communityResultRows.Children.Clear();
                for (var index = 0; index < 3; index++) _communityResultRows.Children.Add(CreateSkeletonRow(72));
            });
        }
        catch (OperationCanceledException) { }
    }

    private void EnqueueCommunityDownload(CommunityProject project, CommunityFile file)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ChocoMochaLauncher");
        var displayTitle = project.TranslatedTitle ?? project.Title;
        var spec = new PersistedDownloadSpec("CommunityDownloadOnly", project.Type, file, directory, displayTitle);
        _services.DownloadQueue.Enqueue($"仅下载{CommunityTypeName(project.Type)}：{project.Title}", async context =>
        {
            context.SetState(DownloadTaskState.Downloading);
            var path = await _services.CommunityInstaller.DownloadOnlyAsync(
                file,
                directory,
                project.Type,
                displayTitle,
                context.Report,
                context.CancellationToken);
            context.SetState(DownloadTaskState.Completed);
            await Dispatcher.InvokeAsync(() =>
            {
                if (_downloadResultsStatus is not null)
                    _downloadResultsStatus.Text = $"{CommunityTypeName(project.Type)}已下载到：{path}";
                if (_downloadResults is not null)
                {
                    _downloadResults.Children.Add(ActionButton("在文件夹中显示", "SecondaryButton", (_, _) =>
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                    }, new Thickness(0, 8, 0, 0)));
                }
                ShowToast($"已下载：{Path.GetFileName(path)}");
            });
        }, spec);
        ShowToast($"已加入仅下载队列：{file.FileName}");
    }

    private Task EnqueueCommunityInstallAsync(CommunityProject project, CommunityFile file)
    {
        var type = project.Type;
        if (type == CommunityResourceType.Modpack)
        {
            var folder = SelectGameFolderForInstall("选择整合包安装文件夹");
            if (folder is null) { ShowChocoMessage("需要游戏文件夹", "先添加游戏文件夹以导入整合包。"); return Task.CompletedTask; }
            var safe = GameInstallService.NormalizeInstanceName(project.Title + "-" + file.DisplayName);
            var cache = LauncherPaths.ModpackCacheDirectory;
            _services.DownloadQueue.Enqueue($"下载并安装整合包：{project.Title}", async context =>
            {
                context.SetState(DownloadTaskState.Downloading);
                var archivePath = await _services.CommunityInstaller.DownloadOnlyAsync(file, cache, CommunityResourceType.Modpack, project.TranslatedTitle,
                    context.Report, context.CancellationToken);
                context.SetState(DownloadTaskState.Installing);
                var archiveBytes = file.Size > 0 ? file.Size : 0;
                await _services.ModpackInstaller.InstallAsync(new ModpackInstallRequest(folder.Path, archivePath, safe),
                    (received, total, source) => context.Report(archiveBytes + received, total is > 0 ? archiveBytes + total.Value : null, source),
                    context.CancellationToken);
            });
            ShowToast("整合包已加入下载与安装队列");
            return Task.CompletedTask;
        }
        var instance = SelectedDownloadInstance();
        if (instance is null) { ShowChocoMessage("需要目标实例", "先选择一个有效实例。下载不会自动写入其他游戏目录。"); return Task.CompletedTask; }
        string? worldName = null;
        if (type == CommunityResourceType.DataPack)
        {
            worldName = _communityDetailsWorldPicker?.SelectedItem as string ?? _downloadWorldPicker?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(worldName)) { ShowChocoMessage("需要选择存档", "选择数据包要安装到的存档，或使用“仅下载”。"); return Task.CompletedTask; }
        }
        var displayTitle = project.TranslatedTitle ?? project.Title;
        var spec = new PersistedDownloadSpec("CommunityInstall", type, file, instance.Path, displayTitle, worldName);
        _services.DownloadQueue.Enqueue($"安装{CommunityTypeName(type)}：{project.Title}", async context =>
        {
            context.SetState(DownloadTaskState.Installing);
            await _services.CommunityInstaller.InstallAsync(file, instance.Path, type, displayTitle, worldName, context.Report, context.CancellationToken);
            context.SetState(DownloadTaskState.Completed);
        }, spec);
        ShowToast($"{CommunityTypeName(type)}已加入安装队列：{instance.DisplayName}");
        return Task.CompletedTask;
    }

    private async Task ShowModpackTabAsync(int renderGeneration)
    {
        if (_downloadResults is null || _downloadResultsStatus is null) return;
        _downloadResultsStatus.Text = "搜索 CurseForge 与 Modrinth 整合包，或导入本地 .mrpack / CurseForge ZIP。";
        await ShowCommunityTabAsync(CommunityResourceType.Modpack, renderGeneration);
        if (_downloadResults is not null && IsCurrentDownloadRender(renderGeneration, "整合包"))
        {
            var import = ActionButton("导入本地整合包", "SecondaryButton", async (_, _) => await ImportLocalModpackAsync(), new Thickness(0, 0, 0, 8));
            import.HorizontalAlignment = HorizontalAlignment.Left;
            import.IsEnabled = DefaultGameFolder() is not null;
            _downloadResults.Children.Insert(0, import);
        }
    }

    private bool IsCurrentDownloadRender(int renderGeneration, string tab)
    {
        return renderGeneration == _downloadTabRenderGeneration
            && string.Equals(_downloadActiveTab, tab, StringComparison.Ordinal);
    }

    private Task ImportLocalModpackAsync()
    {
        var folder = SelectGameFolderForInstall("选择整合包安装文件夹");
        if (folder is null) { ShowChocoMessage("需要游戏文件夹", "先添加游戏文件夹以导入整合包。"); return Task.CompletedTask; }
        var dialog = new OpenFileDialog { Title = "选择整合包", Filter = "整合包 (*.mrpack;*.zip)|*.mrpack;*.zip", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return Task.CompletedTask;
        ModpackManifest manifest;
        try
        {
            manifest = ModpackInstaller.ReadManifest(dialog.FileName);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShowChocoMessage("无法读取整合包", exception.Message);
            return Task.CompletedTask;
        }
        var defaultName = string.IsNullOrWhiteSpace(manifest.Name) ? Path.GetFileNameWithoutExtension(dialog.FileName) : manifest.Name;
        var name = ShowNamePrompt("安装整合包", defaultName!);
        if (string.IsNullOrWhiteSpace(name)) return Task.CompletedTask;
        _services.DownloadQueue.Enqueue($"安装整合包：{name}", async context =>
        {
            context.SetState(DownloadTaskState.Installing);
            await _services.ModpackInstaller.InstallAsync(new ModpackInstallRequest(folder.Path, dialog.FileName, name), context.Report, context.CancellationToken);
        });
        ShowToast("整合包已加入安装队列");
        return Task.CompletedTask;
    }

    private static string CommunityTypeName(CommunityResourceType type) => type switch
    {
        CommunityResourceType.Mod => "模组", CommunityResourceType.Modpack => "整合包", CommunityResourceType.ResourcePack => "资源包",
        CommunityResourceType.ShaderPack => "光影包", CommunityResourceType.DataPack => "数据包", _ => "资源"
    };

}
