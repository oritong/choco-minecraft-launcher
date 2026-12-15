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
    private void DownloadQueueChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            UpdateDownloadTasksButton();
            if (_currentPage == LauncherPage.DownloadTasks)
            {
                _downloadTasksDirty = false;
                RenderDownloadTaskRows();
            }
            else
            {
                _downloadTasksDirty = true;
            }
        });
    }

    private static bool IsActiveDownloadTask(DownloadTaskState state) => state is
        DownloadTaskState.Queued or DownloadTaskState.Resolving or DownloadTaskState.Downloading
        or DownloadTaskState.Verifying or DownloadTaskState.Extracting or DownloadTaskState.Installing
        or DownloadTaskState.Committing;

    private void UpdateDownloadTasksButton()
    {
        var tasks = _services.DownloadQueue.Tasks;
        var active = tasks.Count(task => IsActiveDownloadTask(task.State));
        var failed = tasks.Count(task => task.State == DownloadTaskState.Failed);
        var paused = tasks.Count(task => task.State == DownloadTaskState.Paused);
        if (DownloadTasksButton is null) return;
        var badgeCount = active > 0 ? active : failed > 0 ? failed : paused;
        DownloadTasksButton.ToolTip = active > 0
            ? $"下载任务 · {active} 个进行中"
            : failed > 0 ? $"下载任务 · {failed} 个任务失败"
            : paused > 0 ? $"下载任务 · {paused} 个任务已暂停" : "下载任务";
        System.Windows.Automation.AutomationProperties.SetName(DownloadTasksButton, DownloadTasksButton.ToolTip.ToString());
        System.Windows.Automation.AutomationProperties.SetHelpText(DownloadTasksButton, "点击进入独立下载任务页面");
        DownloadTasksBadgeText.Text = failed > 0 && active == 0 ? "!" : badgeCount > 99 ? "99+" : badgeCount.ToString();
        DownloadTasksBadgeText.Foreground = (Brush)FindResource(active > 0 ? "BrushCocoa900" : failed > 0 ? "BrushDanger" : "BrushTextPrimary");
        DownloadTasksBadge.Background = (Brush)FindResource(active > 0 ? "BrushOrange500" : failed > 0 ? "BrushDangerSoft" : "BrushCream200");
        DownloadTasksBadge.Visibility = badgeCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        DownloadTasksIcon.Stroke = (Brush)FindResource(active > 0 ? "BrushCaptionIconActive" : failed > 0 ? "BrushDanger" : paused > 0 ? "BrushCaptionIconMuted" : "BrushCaptionForeground");
        if (active > 0)
        {
            if (!_downloadButtonAnimationConfigured)
            {
                if (DownloadTasksIcon.RenderTransform is not TranslateTransform) DownloadTasksIcon.RenderTransform = new TranslateTransform();
                var pulse = new DoubleAnimation(0, 2.0, TimeSpan.FromMilliseconds(650))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Storyboard.SetTarget(pulse, DownloadTasksIcon);
                Storyboard.SetTargetProperty(pulse, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.Y)"));
                _downloadButtonPulseStoryboard = new Storyboard();
                _downloadButtonPulseStoryboard.Children.Add(pulse);
                _downloadButtonAnimationConfigured = true;
            }
            if (SystemParameters.ClientAreaAnimation) _downloadButtonPulseStoryboard?.Begin(this, true);
        }
        else
        {
            _downloadButtonPulseStoryboard?.Stop(this);
            if (DownloadTasksIcon.RenderTransform is TranslateTransform translate) translate.Y = 0;
        }
    }

    private Button? _downloadPauseAllButton;
    private Button? _downloadResumeAllButton;
    private Button? _downloadClearCompletedButton;

    private UIElement BuildDownloadTasksPage()
    {
        _downloadTaskFilter = "全部";
        var content = NewPageContent();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var back = ActionButton("← 返回", "SecondaryButton", (_, _) => _ = ReturnFromDownloadTasksAsync());
        DockPanel.SetDock(back, Dock.Left);
        header.Children.Add(back);
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _downloadPauseAllButton = ActionButton("全部暂停", "SecondaryButton", (_, _) =>
        {
            foreach (var task in _services.DownloadQueue.Tasks.Where(task => task.State is DownloadTaskState.Queued or DownloadTaskState.Resolving or DownloadTaskState.Downloading)) _services.DownloadQueue.Pause(task.Id);
        }, new Thickness(8, 0, 0, 0));
        headerActions.Children.Add(_downloadPauseAllButton);
        _downloadResumeAllButton = ActionButton("全部继续", "PrimaryButton", (_, _) =>
        {
            foreach (var task in _services.DownloadQueue.Tasks.Where(task => task.State == DownloadTaskState.Paused)) _services.DownloadQueue.Resume(task.Id);
        }, new Thickness(8, 0, 0, 0));
        headerActions.Children.Add(_downloadResumeAllButton);
        headerActions.Children.Add(ActionButton("打开下载日志", "SecondaryButton", (_, _) => OpenDownloadLog(), new Thickness(8, 0, 0, 0)));
        DockPanel.SetDock(headerActions, Dock.Right);
        header.Children.Add(headerActions);
        content.Children.Add(header);

        var summary = Card(new StackPanel(), new Thickness(16), new Thickness(0, 0, 0, 12));
        var summaryStack = (StackPanel)summary.Child;
        _downloadTasksSummary = TextSingle("正在读取任务…", 13, FontWeights.Normal, "BrushTextSecondary");
        summaryStack.Children.Add(_downloadTasksSummary);
        _downloadTasksProgress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Height = 6, Margin = new Thickness(0, 8, 0, 0), Background = (Brush)FindResource("BrushCream200"), Foreground = (Brush)FindResource("BrushOrange500") };
        summaryStack.Children.Add(_downloadTasksProgress);
        var summaryActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        _downloadClearCompletedButton = ActionButton("清除已完成", "SecondaryButton", (_, _) =>
        {
            var completedTasks = _services.DownloadQueue.Tasks.Where(task => task.State is DownloadTaskState.Completed or DownloadTaskState.Canceled).ToArray();
            if (completedTasks.Length == 0) return;
            if (!ShowChocoConfirm("清除已完成任务", $"清除 {completedTasks.Length} 个已完成任务？这只会移除列表记录，不会删除现有文件。")) return;
            foreach (var task in completedTasks)
                _services.DownloadQueue.Remove(task.Id);
            ShowToast($"已清除 {completedTasks.Length} 个任务");
        });
        summaryActions.Children.Add(_downloadClearCompletedButton);
        summaryStack.Children.Add(summaryActions);
        content.Children.Add(summary);

        var filters = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, 0, 12) };
        _downloadTaskFilterButtons.Clear();
        foreach (var filter in new[] { "全部", "进行中", "已暂停", "失败", "已完成" })
        {
            var filterButton = new Button
            {
                Content = filter,
                Style = (Style)FindResource("FilterPillButton"),
                Tag = filter == _downloadTaskFilter ? "Selected" : null,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = $"查看{filter}任务"
            };
            filterButton.Click += (_, _) =>
            {
                _downloadTaskFilter = filter;
                RenderDownloadTaskRows();
            };
            _downloadTaskFilterButtons[filter] = filterButton;
            filters.Children.Add(filterButton);
        }
        content.Children.Add(filters);

        _downloadTaskRows = new StackPanel();
        content.Children.Add(_downloadTaskRows);
        return ScrollPage(content);
    }

    private async Task LoadCommunityIconAsync(string? url, Image image, FrameworkElement placeholder, int decodeSize)
    {
        var cancellationToken = _communityImageCancellation?.Token ?? CancellationToken.None;
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            var bitmap = await _services.CommunityImages.GetAsync(url, decodeSize, cancellationToken);
            if (bitmap is null || cancellationToken.IsCancellationRequested) return;
            image.Source = bitmap;
            image.Visibility = Visibility.Visible;
            image.Opacity = 1;
            placeholder.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Community icon failed: {exception.Message}");
            image.Visibility = Visibility.Collapsed;
            placeholder.Visibility = Visibility.Visible;
        }
    }

    private UIElement BuildCommunityProjectDetailsPage()
    {
        var content = NewPageContent();
        content.MaxWidth = 900;
        content.HorizontalAlignment = HorizontalAlignment.Center;
        var backButton = ActionButton("← 返回模组搜索", "SecondaryButton", (_, _) => _ = ReturnFromDownloadSubpageAsync(), new Thickness(0, 0, 0, 12));
        backButton.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(backButton);
        if (_communityProjectDetailsSelection is not { } project)
        {
            content.Children.Add(EmptyCard("没有选择资源", "返回搜索页后选择一个资源。", "返回下载中心", (_, _) => _ = ReturnFromDownloadSubpageAsync()));
            return ScrollPage(content);
        }
        var hero = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var placeholder = PixelMark(56);
        var detailImage = new Image { Width = 56, Height = 56, Stretch = Stretch.Uniform, Opacity = 0 };
        RenderOptions.SetBitmapScalingMode(detailImage, BitmapScalingMode.HighQuality);
        var imageHost = new Grid { Width = 56, Height = 56, Background = (Brush)FindResource("BrushCream100"), ClipToBounds = true };
        imageHost.Children.Add(placeholder);
        imageHost.Children.Add(detailImage);
        detailImage.ImageFailed += (_, _) => { detailImage.Visibility = Visibility.Collapsed; placeholder.Visibility = Visibility.Visible; };
        _ = LoadCommunityIconAsync(project.IconUrl, detailImage, placeholder, 112);
        hero.Children.Add(new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = imageHost });
        var labels = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        labels.Children.Add(TextSingle(project.TranslatedTitle is null ? project.Title : $"{project.TranslatedTitle} | {project.Title}", 20, FontWeights.SemiBold, "BrushTextPrimary"));
        labels.Children.Add(TextSingle(string.Join(" · ", project.CategoryLabels) + $" · {FormatCommunityDownloads(project.DownloadCount)} · 更新 {FormatRelativeTime(project.UpdatedAt)}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        labels.Children.Add(TextSingle(FormatCommunitySources(project.Sources), 12, FontWeights.SemiBold, "BrushOrange700", new Thickness(0, 4, 0, 0)));
        labels.Children.Add(TextSingle($"作者：{project.Author ?? "未知作者"}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        labels.Children.Add(TextMulti(project.Description ?? "暂无简介", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(labels, 1); hero.Children.Add(labels); content.Children.Add(hero);
        var selectors = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        selectors.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _communityDetailsVersionFilter = new ComboBox { ItemsSource = new[] { "全部版本" }.Concat(project.GameVersions.OrderByDescending(item => item, NaturalVersionComparer.Instance)).ToArray(), Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, SelectedIndex = 0, ToolTip = "Minecraft 版本" };
        var selectedVersion = (_downloadMinecraftFilter?.SelectedItem as CommunityVersionOption)?.VersionId;
        if (!string.IsNullOrWhiteSpace(selectedVersion) && _communityDetailsVersionFilter.Items.Contains(selectedVersion)) _communityDetailsVersionFilter.SelectedItem = selectedVersion;
        selectors.Children.Add(_communityDetailsVersionFilter);
        _communityDetailsLoaderFilter = new ComboBox { ItemsSource = new[] { "全部加载器", "Forge", "NeoForge", "Fabric", "Quilt", "LiteLoader" }, Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(8, 0, 0, 0), SelectedIndex = 0, Visibility = project.Type == CommunityResourceType.Mod ? Visibility.Visible : Visibility.Collapsed };
        var selectedLoader = _downloadLoaderFilter?.SelectedItem as string;
        if (!string.IsNullOrWhiteSpace(selectedLoader) && _communityDetailsLoaderFilter.Items.Contains(selectedLoader)) _communityDetailsLoaderFilter.SelectedItem = selectedLoader;
        Grid.SetColumn(_communityDetailsLoaderFilter, 1); selectors.Children.Add(_communityDetailsLoaderFilter);
        var sourceItems = new List<string>();
        if (project.Sources.HasFlag(CommunitySource.CurseForge)) sourceItems.Add("CurseForge");
        if (project.Sources.HasFlag(CommunitySource.Modrinth)) sourceItems.Add("Modrinth");
        if (sourceItems.Count > 1) sourceItems.Insert(0, "全部来源");
        _communityDetailsSourceFilter = new ComboBox { ItemsSource = sourceItems, SelectedIndex = 0, Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(_communityDetailsSourceFilter, project.Type == CommunityResourceType.Mod ? 2 : 1);
        if (project.Type != CommunityResourceType.Mod) Grid.SetColumnSpan(_communityDetailsSourceFilter, 2);
        selectors.Children.Add(_communityDetailsSourceFilter);
        var refreshFiles = ActionButton("读取版本", "PrimaryButton", async (_, _) => await LoadCommunityProjectFilesAsync(), new Thickness(8, 0, 0, 0));
        refreshFiles.Height = 38;
        Grid.SetColumn(refreshFiles, 3);
        selectors.Children.Add(refreshFiles);
        var filters = new StackPanel();
        filters.Children.Add(selectors);
        if (project.Type == CommunityResourceType.DataPack)
        {
            var worlds = SelectedDownloadInstance() is { } instance ? CommunityResourceInstaller.FindWorlds(instance.Path) : [];
            _communityDetailsWorldPicker = new ComboBox { ItemsSource = worlds, SelectedIndex = -1, Style = (Style)FindResource("ChocoComboBox"), ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"), Height = 38, Margin = new Thickness(0, 6, 0, 0), ToolTip = "选择目标存档" };
            ComboBoxPlaceholder.SetText(_communityDetailsWorldPicker, worlds.Count == 0 ? "未发现可用存档（请先进入游戏创建存档，或使用仅下载）" : "选择要安装数据包的目标存档…");
            filters.Children.Add(_communityDetailsWorldPicker);
        }
        else _communityDetailsWorldPicker = null;
        content.Children.Add(InstallSection("版本与安装", filters));
        content.Children.Add(InfoCard("依赖关系", "当前不自动安装或修改依赖；无法确认依赖时请查看来源页面。", "BrushCream200"));
        _communityDetailsFilesPanel = new StackPanel();
        _communityDetailsFilesPanel.Children.Add(TextMulti("正在读取版本…", 12, FontWeights.Normal, "BrushTextSecondary"));
        content.Children.Add(InstallSection("文件列表", _communityDetailsFilesPanel));
        return ScrollPage(content);
    }

    private async Task LoadCommunityProjectFilesAsync()
    {
        if (_communityProjectDetailsSelection is not { } card || _communityDetailsFilesPanel is null) return;
        _communityDetailsFilesPanel.Children.Clear();
        var selectedSource = _communityDetailsSourceFilter?.SelectedItem as string;
        var providers = card.ProviderProjectIds.Where(item => selectedSource switch
        {
            "CurseForge" => item.Key == CommunitySource.CurseForge,
            "Modrinth" => item.Key == CommunitySource.Modrinth,
            _ => true
        }).ToArray();
        var current = SelectedDownloadInstance();
        var gameVersion = _communityDetailsVersionFilter?.SelectedItem as string;
        if (gameVersion == "全部版本") gameVersion = null;
        var loader = _communityDetailsLoaderFilter?.SelectedItem as string;
        if (loader == "全部加载器") loader = null;
        var fileRows = new List<(CommunityProject Project, CommunityFile File)>();
        var errors = new List<string>();
        foreach (var source in providers)
        {
            var providerId = source.Value;
            var provider = source.Key == CommunitySource.CurseForge ? "curseforge" : "modrinth";
            var slug = card.ProviderSlugs.GetValueOrDefault(source.Key) ?? card.Title;
            var project = new CommunityProject(provider, providerId, card.Type, slug, card.Title, card.TranslatedTitle, card.Author ?? "未知作者", card.Description, card.IconUrl, card.DownloadCount, card.UpdatedAt, card.CategoryLabels, card.GameVersions, card.Loaders);
            try
            {
                var files = source.Key == CommunitySource.CurseForge
                    ? await _services.CurseForgeCatalog.GetFilesAsync(project, gameVersion ?? current?.MinecraftVersion, loader ?? current?.Loader)
                    : await _services.ModrinthCatalog.GetFilesAsync(project, gameVersion ?? current?.MinecraftVersion, loader ?? current?.Loader);
                fileRows.AddRange(files.Select(file => (project, file)));
            }
            catch (Exception exception) { errors.Add((source.Key == CommunitySource.CurseForge ? "CurseForge" : "Modrinth") + "：" + exception.Message); }
        }
        if (fileRows.Count == 0)
        {
            _communityDetailsFilesPanel.Children.Add(TextMulti(errors.Count > 0 ? "版本读取失败：" + string.Join("；", errors) : "没有匹配的可下载版本。", 12, FontWeights.Normal, errors.Count > 0 ? "BrushDanger" : "BrushTextSecondary"));
            return;
        }
        foreach (var (project, file) in fileRows.OrderByDescending(item => item.File.PublishedAt).Take(40))
        {
            var row = new Grid { MinHeight = 56, Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            details.Children.Add(TextSingle(file.DisplayName, 13, FontWeights.SemiBold, "BrushTextPrimary"));
            details.Children.Add(TextSingle($"{project.ProviderId} · {file.ReleaseType} · {file.PublishedAt.LocalDateTime:yyyy-MM-dd} · {string.Join(" / ", file.GameVersions.Take(2))}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 2, 0, 0)));
            row.Children.Add(details);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var downloadOnly = ActionButton("仅下载", "SecondaryButton", (_, _) => EnqueueCommunityDownload(project, file), new Thickness(0, 0, 8, 0));
            downloadOnly.Height = 34;
            actions.Children.Add(downloadOnly);
            var installText = project.Type == CommunityResourceType.Modpack ? "安装整合包" : current is null ? "下载并安装" : "安装到「" + MiddleEllipsis(current.DisplayName, 18) + "」";
            var install = ActionButton(installText, "PrimaryButton", async (_, _) => await EnqueueCommunityInstallAsync(project, file));
            install.Height = 34;
            var canInstall = project.Type == CommunityResourceType.Modpack
                ? _downloadGameFolders.Any(folder => folder.IsAvailable)
                : current is not null
                    && (gameVersion is null || string.Equals(gameVersion, current.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
                    && (loader is null || string.Equals(loader, current.Loader, StringComparison.OrdinalIgnoreCase))
                    && (file.GameVersions.Count == 0 || current.MinecraftVersion is not null && file.GameVersions.Contains(current.MinecraftVersion, StringComparer.OrdinalIgnoreCase))
                    && (file.Loaders.Count == 0 || file.Loaders.Contains(current.Loader, StringComparer.OrdinalIgnoreCase));
            install.IsEnabled = canInstall;
            install.ToolTip = canInstall ? installText : current is null ? "先在实例页打开一个有效实例" : "所选版本或加载器与当前实例不一致，请仅下载或切换当前实例";
            actions.Children.Add(install);
            Grid.SetColumn(actions, 1); row.Children.Add(actions);
            _communityDetailsFilesPanel.Children.Add(new Border { BorderBrush = (Brush)FindResource("BrushCream200"), BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
        }
        if (errors.Count > 0) _communityDetailsFilesPanel.Children.Add(TextMulti(string.Join("；", errors), 12, FontWeights.Normal, "BrushWarning", new Thickness(0, 8, 0, 0)));
    }

    private void OpenDownloadLog()
    {
        try
        {
            var logPath = LauncherPaths.DownloadLogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            if (!File.Exists(logPath)) File.WriteAllText(logPath, "");
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{logPath}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            ShowToast($"无法打开下载日志：{exception.Message}");
        }
    }

    private void RenderDownloadTaskRows()
    {
        if (_downloadTaskRows is null) return;
        _downloadTaskRows.Children.Clear();
        var allTasks = _services.DownloadQueue.Tasks.ToArray();
        var tasks = allTasks.Where(task => _downloadTaskFilter switch
        {
            "进行中" => IsActiveDownloadTask(task.State),
            "已暂停" => task.State == DownloadTaskState.Paused,
            "失败" => task.State == DownloadTaskState.Failed,
            "已完成" => task.State is DownloadTaskState.Completed or DownloadTaskState.Canceled,
            _ => true
        }).ToArray();

        var completed = allTasks.Count(task => task.State == DownloadTaskState.Completed);
        var active = allTasks.Count(task => IsActiveDownloadTask(task.State));
        var paused = allTasks.Count(task => task.State == DownloadTaskState.Paused);
        var failed = allTasks.Count(task => task.State == DownloadTaskState.Failed);
        var removable = allTasks.Count(task => task.State is DownloadTaskState.Completed or DownloadTaskState.Canceled);
        if (_downloadPauseAllButton is not null) _downloadPauseAllButton.IsEnabled = active > 0;
        if (_downloadResumeAllButton is not null) _downloadResumeAllButton.IsEnabled = paused > 0;
        if (_downloadClearCompletedButton is not null) _downloadClearCompletedButton.IsEnabled = removable > 0;
        if (_downloadTaskFilterButtons.Count > 0)
        {
            foreach (var pair in _downloadTaskFilterButtons)
            {
                var count = pair.Key switch
                {
                    "进行中" => active,
                    "已暂停" => paused,
                    "失败" => failed,
                    "已完成" => removable,
                    _ => allTasks.Length
                };
                pair.Value.Content = $"{pair.Key} {count}";
                pair.Value.Tag = pair.Key == _downloadTaskFilter ? "Selected" : null;
            }
        }
        var totalBytes = allTasks.Where(task => IsActiveDownloadTask(task.State) && task.TotalBytes is > 0).Sum(task => task.TotalBytes!.Value);
        var receivedBytes = allTasks.Where(task => IsActiveDownloadTask(task.State)).Sum(task => task.BytesReceived);
        var speed = allTasks.Where(task => IsActiveDownloadTask(task.State)).Sum(task => task.BytesPerSecond);
        var remaining = allTasks.Where(task => IsActiveDownloadTask(task.State)).Select(task => task.EstimatedRemaining).Where(value => value is not null).Select(value => value!.Value).DefaultIfEmpty().Max();
        if (_downloadTasksSummary is not null)
        {
            var totalText = totalBytes > 0 ? $" · {FormatBytes(receivedBytes)} / {FormatBytes(totalBytes)}" : string.Empty;
            var speedText = speed > 0 ? $" · {FormatBytes((long)speed)}/s" : string.Empty;
            var remainingText = remaining > TimeSpan.Zero ? $" · 剩余约 {remaining:mm\\:ss}" : string.Empty;
            var activeText = active == 0 ? "没有进行中的任务" : $"{active} 个进行中";
            _downloadTasksSummary.Text = $"{allTasks.Length} 个任务 · {activeText} · {failed} 个失败 · {completed} 个已完成{totalText}{speedText}{remainingText}";
        }
        if (_downloadTasksProgress is not null)
        {
            _downloadTasksProgress.Maximum = Math.Max(1, totalBytes);
            _downloadTasksProgress.Value = Math.Min(receivedBytes, _downloadTasksProgress.Maximum);
            _downloadTasksProgress.IsIndeterminate = active > 0 && totalBytes <= 0;
            _downloadTasksProgress.Visibility = active > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (tasks.Length == 0)
        {
            var isFiltered = _downloadTaskFilter != "全部" && allTasks.Length > 0;
            _downloadTaskRows.Children.Add(EmptyCard(isFiltered ? "这个分类里没有任务" : "还没有下载任务", isFiltered ? "切换到「全部」查看其他任务。" : "从下载中心安装游戏、加载器或社区资源，任务会出现在这里。", isFiltered ? null : "去下载中心", isFiltered ? null : (_, _) => _ = NavigateAsync(LauncherPage.Downloads)));
            return;
        }

        foreach (var task in tasks)
        {
            var card = new StackPanel();
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleRow.Children.Add(TextSingle(task.Title, 13, FontWeights.SemiBold, "BrushTextPrimary"));
            var stateBadge = task.State switch
            {
                DownloadTaskState.Failed => Badge("失败", "BrushDangerSoft", "BrushDanger"),
                DownloadTaskState.Completed => Badge("已完成", "BrushCream200", "BrushSuccess"),
                DownloadTaskState.Paused => Badge("已暂停", "BrushCream200", "BrushCocoa600"),
                _ when IsActiveDownloadTask(task.State) => Badge(DownloadTaskStateLabel(task.State), "BrushOrange200", "BrushOrange700"),
                _ => Badge(DownloadTaskStateLabel(task.State), "BrushCream200", "BrushCocoa600")
            };
            Grid.SetColumn(stateBadge, 1);
            titleRow.Children.Add(stateBadge);
            card.Children.Add(titleRow);
            var total = task.TotalBytes is > 0 ? $" / {FormatBytes(task.TotalBytes.Value)}" : string.Empty;
            var rowSpeed = task.BytesPerSecond > 0 ? $" · {FormatBytes((long)task.BytesPerSecond)}/s" : string.Empty;
            var rowRemaining = task.EstimatedRemaining is { } eta ? $" · 剩余 {eta:mm\\:ss}" : string.Empty;
            var error = task.Error is null ? string.Empty : $" · {task.Error}";
            card.Children.Add(TextSingle($"{DownloadTaskStateLabel(task.State)}{(task.Source is null ? string.Empty : " · " + task.Source)} · {FormatBytes(task.BytesReceived)}{total}{rowSpeed}{rowRemaining}{error}", 12, FontWeights.Normal, task.State == DownloadTaskState.Failed ? "BrushDanger" : "BrushTextSecondary", new Thickness(0, 4, 0, 8)));
            if (task.TotalBytes is > 0)
            {
                card.Children.Add(new ProgressBar
                {
                    Minimum = 0,
                    Maximum = task.TotalBytes.Value,
                    Value = Math.Min(task.BytesReceived, task.TotalBytes.Value),
                    Height = 5,
                    Margin = new Thickness(0, 0, 0, 8),
                    Background = (Brush)FindResource("BrushCream200"),
                    Foreground = (Brush)FindResource("BrushOrange500")
                });
            }

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            if (task.State == DownloadTaskState.Paused)
            {
                var resumeButton = ActionButton("继续", "PrimaryButton", (_, _) => _services.DownloadQueue.Resume(task.Id), new Thickness(0, 0, 8, 0));
                resumeButton.IsEnabled = _services.DownloadQueue.CanResume(task.Id);
                actions.Children.Add(resumeButton);
                actions.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => _services.DownloadQueue.Cancel(task.Id), new Thickness(0, 0, 8, 0)));
            }
            else if (IsActiveDownloadTask(task.State))
            {
                if (task.State is not (DownloadTaskState.Verifying or DownloadTaskState.Extracting or DownloadTaskState.Installing or DownloadTaskState.Committing))
                    actions.Children.Add(ActionButton("暂停", "SecondaryButton", (_, _) => _services.DownloadQueue.Pause(task.Id), new Thickness(0, 0, 8, 0)));
                if (task.State != DownloadTaskState.Committing)
                    actions.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => _services.DownloadQueue.Cancel(task.Id), new Thickness(0, 0, 8, 0)));
            }
            if (task.State is DownloadTaskState.Failed or DownloadTaskState.Canceled)
            {
                var canRetry = _services.DownloadQueue.CanRetry(task.Id);
                var retryButton = ActionButton("重试", "SecondaryButton", (_, _) => _services.DownloadQueue.Retry(task.Id), new Thickness(0, 0, 8, 0));
                retryButton.IsEnabled = canRetry;
                if (!canRetry) retryButton.ToolTip = "上次启动的任务未保留重试上下文，请从原下载页重新发起";
                actions.Children.Add(retryButton);
            }
            if (task.State == DownloadTaskState.Failed)
                actions.Children.Add(ActionButton("复制错误", "SecondaryButton", (_, _) => { Clipboard.SetText($"{task.Title}\n{task.Error ?? "未知错误"}"); ShowToast("错误信息已复制"); }, new Thickness(0, 0, 8, 0)));
            if (task.State is DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled)
                actions.Children.Add(ActionButton("删除任务", "SecondaryButton", (_, _) => _services.DownloadQueue.Remove(task.Id)));
            card.Children.Add(actions);
            _downloadTaskRows.Children.Add(Card(card, new Thickness(12), new Thickness(0, 0, 0, 8)));
        }
    }

    private async Task OpenDownloadTasksPageAsync()
    {
        if (_currentPage == LauncherPage.DownloadTasks) return;
        _downloadTasksReturnState = new PageReturnState(
            _currentPage,
            _currentPage == LauncherPage.InstanceDetails ? _instanceDetailKey : null,
            _currentPage == LauncherPage.Downloads ? _downloadActiveTab : null,
            _currentPage == LauncherPage.InstanceDetails ? _instanceDetailTabIndex : null,
            GetCurrentScrollOffset(),
            _currentPage == LauncherPage.GameVersionInstall ? _gameVersionInstallSelection?.Id : null,
            _currentPage == LauncherPage.CommunityProjectDetails ? _communityProjectDetailsKey : null);
        await NavigateAsync(LauncherPage.DownloadTasks, clearDownloadTasksReturn: false);
    }

    private async Task ReturnFromDownloadTasksAsync()
    {
        var state = _downloadTasksReturnState;
        _downloadTasksReturnState = null;
        if (state is null)
        {
            await NavigateAsync(LauncherPage.Downloads);
            return;
        }

        switch (state.Page)
        {
            case LauncherPage.InstanceDetails:
                await RestoreInstanceDetailsAsync(state.InstanceKey, state.InstanceDetailTabIndex, state.ScrollOffset);
                break;
            case LauncherPage.Downloads:
                _downloadActiveTab = state.DownloadTab ?? "游戏";
                await NavigateAsync(LauncherPage.Downloads);
                RestoreScrollOffsetAfterLoad(state.ScrollOffset);
                break;
            case LauncherPage.GameVersionInstall:
                await NavigateAsync(LauncherPage.GameVersionInstall);
                RestoreScrollOffsetAfterLoad(state.ScrollOffset);
                break;
            case LauncherPage.CommunityProjectDetails:
                await NavigateAsync(LauncherPage.CommunityProjectDetails);
                RestoreScrollOffsetAfterLoad(state.ScrollOffset);
                break;
            default:
                await NavigateAsync(state.Page);
                RestoreScrollOffsetAfterLoad(state.ScrollOffset);
                break;
        }
    }

    private async Task RestoreInstanceDetailsAsync(string? instanceKey, int? tabIndex, double scrollOffset)
    {
        var instances = await _services.InstanceCatalog.RefreshAsync();
        var instance = instances.FirstOrDefault(candidate => string.Equals(candidate.Key, instanceKey, StringComparison.OrdinalIgnoreCase));
        if (instance is null)
        {
            _currentPage = LauncherPage.Instances;
            SetSelectedNavigation(LauncherPage.Instances);
            SetPageHeading(LauncherPage.Instances);
            PageHost.Content = BuildInstanceLibraryPage(instances);
            ShowToast("原实例已不存在，已返回实例列表");
            return;
        }

        _currentPage = LauncherPage.InstanceDetails;
        _instanceDetailKey = instance.Key;
        _instanceDetailTabIndex = tabIndex ?? 0;
        SetSelectedNavigation(LauncherPage.InstanceDetails);
        SetPageHeading(LauncherPage.InstanceDetails);
        PageHost.Content = BuildInstanceDetailsPage(instance);
        RestoreScrollOffsetAfterLoad(scrollOffset);
    }

    private double GetCurrentScrollOffset()
    {
        if (PageHost.Content is ScrollViewer viewer) return viewer.VerticalOffset;
        return _currentPage == LauncherPage.Downloads && _downloadScrollViewer is not null
            ? _downloadScrollViewer.VerticalOffset
            : 0;
    }

    private void RestoreScrollOffsetAfterLoad(double offset)
    {
        if (offset <= 0) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (PageHost.Content is ScrollViewer viewer)
                viewer.ScrollToVerticalOffset(offset);
            else if (_currentPage == LauncherPage.Downloads && _downloadScrollViewer is not null)
                _downloadScrollViewer.ScrollToVerticalOffset(offset);
        }));
    }
    private static string FormatBytes(long bytes) => bytes < 1024 * 1024 ? $"{bytes / 1024.0:N0} KiB" : $"{bytes / 1024.0 / 1024.0:N1} MiB";

    private static string DownloadTaskStateLabel(DownloadTaskState state) => state switch
    {
        DownloadTaskState.Queued => "排队中",
        DownloadTaskState.Resolving => "解析中",
        DownloadTaskState.Downloading => "下载中",
        DownloadTaskState.Verifying => "校验中",
        DownloadTaskState.Extracting => "解压中",
        DownloadTaskState.Installing => "安装中",
        DownloadTaskState.Committing => "提交中",
        DownloadTaskState.Paused => "已暂停",
        DownloadTaskState.Completed => "已完成",
        DownloadTaskState.Failed => "失败",
        DownloadTaskState.Canceled => "已取消",
        _ => state.ToString()
    };

}
