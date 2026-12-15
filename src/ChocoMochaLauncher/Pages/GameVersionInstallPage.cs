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
    private LoaderVersionEntry? _gameVersionInstallOptiFineVersion;
    private string? _gameVersionInstallOptiFineError;

    private void ResetOptiFineInstallSelection()
    {
        _gameVersionInstallOptiFineVersion = null;
        _gameVersionInstallOptiFineError = null;
    }

    private UIElement BuildGameVersionInstallPage()
    {
        var content = NewPageContent();
        content.MaxWidth = 860;
        content.HorizontalAlignment = HorizontalAlignment.Center;
        var back = ActionButton("← 返回下载中心", "SecondaryButton", (_, _) => _ = ReturnFromDownloadSubpageAsync(), new Thickness(0, 0, 0, 12));
        back.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(back);
        if (_gameVersionInstallSelection is not { } version)
        {
            content.Children.Add(EmptyCard("没有选择游戏版本", "返回游戏列表后选择一个版本。", "返回下载中心", (_, _) => _ = ReturnFromDownloadSubpageAsync()));
            return ScrollPage(content);
        }

        var hero = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var heroIcon = new Image
        {
            Width = 48,
            Height = 48,
            Stretch = Stretch.Uniform,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Source = InstanceIconAssets.GetSource(ResolveInstallHeroAsset(version))
        };
        RenderOptions.SetBitmapScalingMode(heroIcon, BitmapScalingMode.HighQuality);
        hero.Children.Add(heroIcon);
        var heroText = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        heroText.Children.Add(TextSingle(version.Id, 20, FontWeights.SemiBold, "BrushTextPrimary"));
        heroText.Children.Add(TextMulti($"{GameVersionCategoryName(version)} · 发布于 {version.ReleaseTime.LocalDateTime:yyyy-MM-dd} · 将创建一个新的独立实例。", 12, FontWeights.Normal, "BrushTextSecondary"));
        hero.Children.Add(heroText);
        content.Children.Add(hero);

        var folders = _downloadGameFolders.Where(folder => folder.IsAvailable).ToArray();
        var initialFolder = folders.FirstOrDefault(folder => string.Equals(folder.Path, InstanceCatalog.DefaultGameFolderPath, StringComparison.OrdinalIgnoreCase)) ?? folders.FirstOrDefault();
        var folderPicker = new ComboBox
        {
            ItemsSource = folders,
            ItemTemplate = (DataTemplate)FindResource("GameFolderOptionTemplate"),
            SelectedItem = initialFolder,
            Style = (Style)FindResource("ChocoComboBox"),
            ItemContainerStyle = (Style)FindResource("ChocoComboBoxItem"),
            Height = 40,
            IsEnabled = folders.Length > 0
        };
        ComboBoxPlaceholder.SetText(folderPicker, "没有可用的游戏文件夹，请先去实例页添加");
        var nameInput = new TextBox
        {
            Style = (Style)FindResource("LauncherTextBox"),
            Text = _gameVersionInstallInstanceName ?? version.Id,
            MaxLength = 70,
            Height = 38,
            MinWidth = 180
        };
        _gameInstallTargetPath = TextSingle("", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 0));
        _gameInstallNameError = TextSingle("", 12, FontWeights.Normal, "BrushDanger", new Thickness(0, 4, 0, 0));
        var optiCompatError = LoaderInstallService.GetOptiFineCompatibilityError(version.Id, _gameVersionInstallLoader);
        CheckBox? optiCheck = null;
        TextBlock? summaryText = null;
        Button? start = null;
        var restoreName = ActionButton("恢复默认", "SecondaryButton", (_, _) =>
        {
            _gameVersionInstallNameEdited = false;
            UpdateInstallNameWhenAutomatic(nameInput, version);
            RefreshInstallValidation();
        }, new Thickness(8, 0, 0, 0));

        var target = new StackPanel();
        target.Children.Add(TextMulti("目标游戏文件夹", 13, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        target.Children.Add(folderPicker);
        if (folders.Length == 0)
        {
            var goInstances = ActionButton("去实例页添加游戏文件夹", "SecondaryButton", (_, _) => _ = NavigateAsync(LauncherPage.Instances), new Thickness(0, 8, 0, 0));
            goInstances.HorizontalAlignment = HorizontalAlignment.Left;
            target.Children.Add(goInstances);
        }
        var nameRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.Children.Add(nameInput);
        Grid.SetColumn(restoreName, 1); nameRow.Children.Add(restoreName);
        target.Children.Add(TextMulti("实例名称", 13, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        target.Children.Add(nameRow);
        target.Children.Add(_gameInstallTargetPath);
        target.Children.Add(_gameInstallNameError);
        content.Children.Add(InstallSection("安装目标", target));

        var loadersPanel = new StackPanel();
        loadersPanel.Children.Add(TextMulti("最多选择一个加载器。安装会先解析版本与依赖，失败时保留错误日志并清理草稿。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 8)));
        foreach (var loader in new[] { "原版", "Forge", "NeoForge", "Fabric", "Quilt", "LiteLoader" })
        {
            var loaderStack = new StackPanel();
            var radio = new RadioButton
            {
                GroupName = "GameLoader",
                IsChecked = string.Equals(_gameVersionInstallLoader ?? "原版", loader, StringComparison.OrdinalIgnoreCase),
                Style = (Style)FindResource("ChocoRadioButton"),
                Margin = new Thickness(0, 0, 0, 0),
                Tag = loader
            };
            var loaderSummary = loader == "原版"
                ? "不安装加载器"
                : string.Equals(_gameVersionInstallLoader, loader, StringComparison.OrdinalIgnoreCase) && _gameVersionInstallLoaderVersion is { } selectedLoader
                    ? $"{selectedLoader.Version} · {(selectedLoader.Stable ? "稳定版" : "开发版")}"
                    : "选择版本";
            var iconAsset = loader == "原版"
                ? InstanceIconAssets.AssetForVersionKind(GameVersionCategoryToKind(GameVersionCategory(version)))
                : InstanceIconAssets.AssetForLoader(loader.ToLowerInvariant());
            radio.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { InstanceIconAssets.Create(iconAsset, 20), TextSingle(loader, 13, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(8, 0, 12, 0)), TextSingle(loaderSummary, 12, FontWeights.Normal, "BrushTextSecondary") }
            };
            radio.Checked += async (_, _) =>
            {
                var scrollOffset = GetCurrentScrollOffset();
                _gameVersionInstallLoader = loader == "原版" ? null : loader;
                _gameVersionInstallLoaderVersion = loader == "原版" ? null : _gameVersionInstallLoaderVersion?.Loader == loader ? _gameVersionInstallLoaderVersion : null;
                _gameVersionInstallExpandedLoader = loader == "原版" ? null : loader;
                _gameVersionInstallLoaderError = null;
                UpdateInstallNameWhenAutomatic(nameInput, version);
                if (loader != "原版") await LoadGameLoaderVersionsAsync(loader);
                await NavigateAsync(LauncherPage.GameVersionInstall);
                RestoreScrollOffsetAfterLoad(scrollOffset);
            };
            loaderStack.Children.Add(radio);
            if (_gameVersionInstallExpandedLoader == loader && loader != "原版")
                loaderStack.Children.Add(BuildLoaderVersionList(loader, nameInput, version));
            loadersPanel.Children.Add(new Border
            {
                Background = (Brush)FindResource("BrushCream50"),
                BorderBrush = (Brush)FindResource("BrushCream200"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 8, 8, 8),
                Margin = new Thickness(0, 0, 0, 4),
                Child = loaderStack
            });
        }
        content.Children.Add(InstallSection("模组加载器", loadersPanel));

        var opti = new StackPanel();
        optiCheck = new CheckBox
        {
            Content = _gameVersionInstallOptiFine && _gameVersionInstallOptiFineVersion is { } chosenOpti
                ? $"安装 OptiFine（已选：{chosenOpti.Version}）"
                : "安装 OptiFine",
            IsChecked = _gameVersionInstallOptiFine,
            Style = (Style)FindResource("ChocoCheckBox")
        };
        var optiHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        optiHeader.Children.Add(InstanceIconAssets.Create("GrassPath.png", 20));
        optiHeader.Children.Add(TextMulti("OptiFine（可选）", 14, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(8, 0, 8, 0)));
        var optiBadgeHost = new ContentControl { VerticalAlignment = VerticalAlignment.Center };
        optiHeader.Children.Add(optiBadgeHost);
        var optiVersionHost = new StackPanel();

        void RenderOptiFineHost()
        {
            optiCheck.Content = _gameVersionInstallOptiFine && _gameVersionInstallOptiFineVersion is { } chosen
                ? $"安装 OptiFine（已选：{chosen.Version}）"
                : "安装 OptiFine";
            optiBadgeHost.Content = optiCompatError is not null && _gameVersionInstallOptiFine
                ? BadgeControls.Danger("不兼容")
                : _gameVersionInstallOptiFine && _gameVersionInstallOptiFineVersion is not null
                    ? BadgeControls.Success("已选择")
                    : BadgeControls.Neutral("可选补丁");

            optiVersionHost.Children.Clear();
            if (!_gameVersionInstallOptiFine) return;
            if (optiCompatError is not null)
                optiVersionHost.Children.Add(TextMulti(optiCompatError, 12, FontWeights.SemiBold, "BrushDanger", new Thickness(0, 8, 0, 0)));
            else
                optiVersionHost.Children.Add(BuildOptiFineVersionList(nameInput, version));
        }

        var optiPanel = new StackPanel();
        optiPanel.Children.Add(optiHeader);
        optiPanel.Children.Add(opti);
        content.Children.Add(Card(optiPanel, new Thickness(12), new Thickness(0, 0, 0, 8)));
        opti.Children.Add(optiCheck);
        opti.Children.Add(TextMulti("性能优化补丁，不是模组加载器。安装器会在下载后校验 Config.class 与补丁文件。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        opti.Children.Add(optiVersionHost);

        var summary = new StackPanel();
        summaryText = TextSingle("", 13, FontWeights.SemiBold, "BrushTextPrimary");
        summary.Children.Add(summaryText);
        start = ActionButton("开始安装", "PrimaryButton", (_, _) => StartGameVersionInstall(version, folderPicker.SelectedItem as GameFolder, nameInput.Text), new Thickness(0));
        _gameInstallStartButton = start;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => _ = ReturnFromDownloadSubpageAsync(), new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(start);
        summary.Children.Add(buttons);
        content.Children.Add(InstallSection("安装摘要", summary));

        void RefreshHeroIcon() => heroIcon.Source = InstanceIconAssets.GetSource(ResolveInstallHeroAsset(version));

        optiCheck.Checked += async (_, _) =>
        {
            _gameVersionInstallOptiFine = true;
            RefreshHeroIcon();
            UpdateInstallNameWhenAutomatic(nameInput, version);
            RenderOptiFineHost();
            RefreshInstallValidation();
            if (optiCompatError is not null) return;
            try
            {
                await LoadOptiFineVersionsAsync();
                if (!ReferenceEquals(_gameVersionInstallSelection, version) || !_gameVersionInstallOptiFine) return;
                RenderOptiFineHost();
                RefreshInstallValidation();
            }
            catch (Exception exception)
            {
                _gameVersionInstallOptiFineError = exception.Message;
                RenderOptiFineHost();
                RefreshInstallValidation();
            }
        };
        optiCheck.Unchecked += (_, _) =>
        {
            _gameVersionInstallOptiFine = false;
            _gameVersionInstallOptiFineError = null;
            RefreshHeroIcon();
            UpdateInstallNameWhenAutomatic(nameInput, version);
            RenderOptiFineHost();
            RefreshInstallValidation();
        };
        RenderOptiFineHost();

        void RefreshInstallValidation()
        {
            _gameVersionInstallInstanceName = nameInput.Text;
            var folder = folderPicker.SelectedItem as GameFolder;
            var name = nameInput.Text.Trim();
            var error = ValidateGameInstallTarget(folder, name);
            if (_gameVersionInstallLoader is not null && _gameVersionInstallLoaderVersion is null)
                error ??= "请先选择一个加载器版本。";
            if (_gameVersionInstallOptiFine)
            {
                if (optiCompatError is not null)
                    error ??= optiCompatError;
                else if (_gameVersionInstallOptiFineVersion is null)
                    error ??= "请先选择一个 OptiFine 版本。";
            }
            _gameInstallNameError.Text = error ?? string.Empty;
            _gameInstallNameError.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
            _gameInstallTargetPath.Text = folder is null ? "先去实例页添加游戏文件夹" : Path.Combine(folder.Path, "versions", name);
            var loaderLabel = _gameVersionInstallLoader is null ? "原版" : $"{_gameVersionInstallLoader} {_gameVersionInstallLoaderVersion?.Version ?? string.Empty}";
            var optiLabel = _gameVersionInstallOptiFine ? $"OptiFine {_gameVersionInstallOptiFineVersion?.Version ?? string.Empty}".Trim() : "无 OptiFine";
            if (summaryText is not null) summaryText.Text = $"{version.Id} · {loaderLabel} · {optiLabel}\n目标：{(folder is null ? "未选择" : Path.Combine(folder.Path, "versions", name))}\n安装会按解析、下载、安装、提交阶段执行，失败会自动清理草稿";
            if (start is not null)
            {
                start.IsEnabled = error is null && !_gameVersionInstallBusy;
                start.Content = _gameVersionInstallBusy ? "正在安装…" : "开始安装";
            }
        }

        folderPicker.SelectionChanged += (_, _) => RefreshInstallValidation();
        nameInput.TextChanged += (_, _) =>
        {
            if (nameInput.IsKeyboardFocused) _gameVersionInstallNameEdited = true;
            RefreshInstallValidation();
        };
        RefreshInstallValidation();
        return ScrollPage(content);
    }

    private Border InstallSection(string title, UIElement child)
    {
        var panel = new StackPanel();
        panel.Children.Add(TextMulti(title, 14, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 8)));
        panel.Children.Add(child);
        return Card(panel, new Thickness(12), new Thickness(0, 0, 0, 8));
    }

    private FrameworkElement BuildLoaderVersionList(string loader, TextBox nameInput, MinecraftVersionEntry minecraft) =>
        BuildVersionSelectionList(
            loader,
            minecraft,
            _gameVersionInstallLoaderError,
            _gameVersionInstallLoaderVersion,
            async () => await LoadGameLoaderVersionsAsync(loader),
            async item =>
            {
                var scrollOffset = GetCurrentScrollOffset();
                _gameVersionInstallLoader = loader;
                _gameVersionInstallLoaderVersion = item;
                UpdateInstallNameWhenAutomatic(nameInput, minecraft);
                await NavigateAsync(LauncherPage.GameVersionInstall);
                RestoreScrollOffsetAfterLoad(scrollOffset);
            });

    private FrameworkElement BuildOptiFineVersionList(TextBox nameInput, MinecraftVersionEntry minecraft) =>
        BuildVersionSelectionList(
            "OptiFine",
            minecraft,
            _gameVersionInstallOptiFineError,
            _gameVersionInstallOptiFineVersion,
            async () => await LoadOptiFineVersionsAsync(),
            async item =>
            {
                var scrollOffset = GetCurrentScrollOffset();
                _gameVersionInstallOptiFineVersion = item;
                UpdateInstallNameWhenAutomatic(nameInput, minecraft);
                await NavigateAsync(LauncherPage.GameVersionInstall);
                RestoreScrollOffsetAfterLoad(scrollOffset);
            });

    private FrameworkElement BuildVersionSelectionList(
        string loader,
        MinecraftVersionEntry minecraft,
        string? loadError,
        LoaderVersionEntry? currentSelection,
        Func<Task> reload,
        Func<LoaderVersionEntry, Task> onSelect)
    {
        var panel = new StackPanel { Margin = new Thickness(24, 4, 0, 4) };
        var key = loader + ":" + minecraft.Id;
        if (loadError is { } error)
        {
            panel.Children.Add(TextMulti("版本读取失败：" + error, 12, FontWeights.Normal, "BrushDanger"));
            panel.Children.Add(ActionButton("重试", "SecondaryButton", async (_, _) => { await reload(); await NavigateAsync(LauncherPage.GameVersionInstall); }, new Thickness(0, 4, 0, 0)));
            return panel;
        }
        if (!_loaderVersionCache.TryGetValue(key, out var versions))
        {
            panel.Children.Add(TextMulti($"正在读取真实 {loader} 版本…", 12, FontWeights.Normal, "BrushTextSecondary"));
            return panel;
        }
        if (versions.Count == 0)
        {
            panel.Children.Add(TextMulti($"这个 Minecraft 版本没有可用的 {loader} 版本。", 12, FontWeights.Normal, "BrushTextSecondary"));
            return panel;
        }

        var ordered = versions.OrderByDescending(item => item.Version, NaturalVersionComparer.Instance).ToArray();
        var latest = ordered[0];
        var stable = ordered.FirstOrDefault(item => item.Stable || item.Recommended);
        var pinned = new List<(LoaderVersionEntry Entry, bool IsLatest, bool IsStable)> { (latest, true, stable?.Version.Equals(latest.Version, StringComparison.OrdinalIgnoreCase) == true) };
        if (stable is not null && !stable.Version.Equals(latest.Version, StringComparison.OrdinalIgnoreCase)) pinned.Add((stable, false, true));
        panel.Children.Add(TextSingle("置顶版本", 12, FontWeights.SemiBold, "BrushTextSecondary", new Thickness(0, 0, 0, 4)));
        foreach (var item in pinned) panel.Children.Add(BuildLoaderVersionRow(item.Entry, item.IsLatest, item.IsStable, currentSelection, onSelect));
        if (stable is null) panel.Children.Add(TextSingle("暂无稳定版", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 4, 0, 4)));
        var rest = ordered.Where(item => !pinned.Any(top => top.Entry.Version.Equals(item.Version, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (rest.Length > 0)
        {
            var expander = new Expander { Header = $"全部版本 ({versions.Count})", IsExpanded = false, Margin = new Thickness(0, 4, 0, 0) };
            var rows = new StackPanel { MaxHeight = 280 };
            foreach (var item in rest) rows.Children.Add(BuildLoaderVersionRow(item, false, item.Stable || item.Recommended, currentSelection, onSelect));
            expander.Content = ScrollFactories.ChocoNested(rows, 280, 0);
            panel.Children.Add(expander);
        }
        return panel;
    }

    private FrameworkElement BuildLoaderVersionRow(
        LoaderVersionEntry item,
        bool latest,
        bool stable,
        LoaderVersionEntry? currentSelection,
        Func<LoaderVersionEntry, Task> onSelect)
    {
        var isSelected = string.Equals(currentSelection?.Version, item.Version, StringComparison.OrdinalIgnoreCase);
        var row = new Grid { Height = 44, Margin = new Thickness(0, 0, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(TextSingle(item.Version, 13, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 8, 0)));
        if (latest) label.Children.Add(Badge("最新", "BrushOrange100", "BrushOrange700", new Thickness(0, 0, 4, 0)));
        if (stable) label.Children.Add(Badge("稳定版", "BrushSuccessSoft", "BrushSuccess"));
        row.Children.Add(label);
        var select = ActionButton(isSelected ? "已选择" : "选择", isSelected ? "PrimaryButton" : "SecondaryButton", async (_, _) => await onSelect(item));
        select.Height = 32;
        select.Padding = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(select, 1); row.Children.Add(select);
        return new Border { BorderBrush = (Brush)FindResource("BrushCream200"), BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    private async Task LoadGameLoaderVersionsAsync(string loader)
    {
        var minecraft = _gameVersionInstallSelection;
        if (minecraft is null) return;
        var key = loader + ":" + minecraft.Id;
        if (_loaderVersionCache.ContainsKey(key)) return;
        _gameVersionInstallLoaderError = null;
        try { _loaderVersionCache[key] = await _services.LoaderInstaller.GetVersionsAsync(loader, minecraft.Id); }
        catch (Exception exception) { _gameVersionInstallLoaderError = exception.Message; }
    }

    private async Task LoadOptiFineVersionsAsync()
    {
        var minecraft = _gameVersionInstallSelection;
        if (minecraft is null) return;
        var key = "OptiFine:" + minecraft.Id;
        if (_loaderVersionCache.TryGetValue(key, out var cached))
        {
            if (_gameVersionInstallOptiFineVersion is null && cached.Count > 0)
            {
                var ordered = cached.OrderByDescending(item => item.Version, NaturalVersionComparer.Instance).ToArray();
                _gameVersionInstallOptiFineVersion = ordered.FirstOrDefault(item => item.Stable) ?? ordered[0];
            }
            return;
        }
        _gameVersionInstallOptiFineError = null;
        try
        {
            var versions = await _services.LoaderInstaller.GetVersionsAsync("OptiFine", minecraft.Id);
            _loaderVersionCache[key] = versions;
            if (_gameVersionInstallOptiFineVersion is null && versions.Count > 0)
            {
                var ordered = versions.OrderByDescending(item => item.Version, NaturalVersionComparer.Instance).ToArray();
                _gameVersionInstallOptiFineVersion = ordered.FirstOrDefault(item => item.Stable) ?? ordered[0];
            }
        }
        catch (Exception exception) { _gameVersionInstallOptiFineError = exception.Message; }
    }

    private void UpdateInstallNameWhenAutomatic(TextBox input, MinecraftVersionEntry version)
    {
        if (_gameVersionInstallNameEdited) return;
        _gameVersionInstallInstanceName = _gameVersionInstallLoader is null && _gameVersionInstallOptiFine
            ? $"{version.Id} OptiFine"
            : BuildGameInstallName(version, _gameVersionInstallLoader, _gameVersionInstallLoaderVersion);
        input.Text = _gameVersionInstallInstanceName;
    }

    private static string BuildGameInstallName(MinecraftVersionEntry version, string? loader, LoaderVersionEntry? selected)
    {
        return loader is null ? version.Id : $"{version.Id} {loader}";
    }

    private string? ValidateGameInstallTarget(GameFolder? folder, string name)
    {
        if (folder is null || !folder.IsAvailable) return "请先在实例页添加并选择一个游戏文件夹。";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 70 || name is "." or ".." || name.EndsWith(' ') || name.EndsWith('.')
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['<', '>', ':', '"', '/', '\\', '|', '?', '*']) >= 0)
            return "实例名包含非法字符，或长度不在 1 到 70 个字符之间。";
        var stem = name.Split('.')[0];
        if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(stem, StringComparer.OrdinalIgnoreCase))
            return "该名称是 Windows 保留名称，请换一个名称。";
        if (Directory.Exists(Path.Combine(folder.Path, "versions", name))) return "该名称已被占用，请修改实例名称。";
        return null;
    }

    private void StartGameVersionInstall(MinecraftVersionEntry version, GameFolder? folder, string name)
    {
        if (_gameVersionInstallBusy || ValidateGameInstallTarget(folder, name) is not null) return;
        _gameVersionInstallBusy = true;
        try
        {
            Guid taskId;
            var instanceName = name.Trim();
            if (_gameVersionInstallLoader is null && !_gameVersionInstallOptiFine)
            {
                taskId = _services.GameInstaller.EnqueueInstall(new GameInstallRequest(folder!.Path, version, instanceName));
            }
            else if (_gameVersionInstallLoader is null)
            {
                var selectedOptiFine = _gameVersionInstallOptiFineVersion ?? throw new InvalidOperationException("请先选择 OptiFine 版本。");
                taskId = _services.LoaderInstaller.EnqueueInstall(folder!.Path, version, selectedOptiFine, instanceName);
            }
            else
            {
                var loader = _gameVersionInstallLoader;
                var selected = _gameVersionInstallLoaderVersion ?? throw new InvalidOperationException("请先选择加载器版本。");
                var selectedOptiFine = _gameVersionInstallOptiFine
                    ? (_gameVersionInstallOptiFineVersion ?? throw new InvalidOperationException("请先选择 OptiFine 版本。"))
                    : null;
                taskId = _services.LoaderInstaller.EnqueueInstall(folder!.Path, version, selected, instanceName, selectedOptiFine);
            }
            ShowToast($"已加入下载队列：{version.Id} · {taskId.ToString("N")[..8]}");
            _gameVersionInstallBusy = false;
            _ = OpenDownloadTasksPageAsync();
        }
        catch (Exception exception)
        {
            _gameVersionInstallBusy = false;
            ShowChocoMessage("无法开始安装", exception.Message);
        }
    }

    private async Task ReturnFromDownloadSubpageAsync()
    {
        var state = _downloadSubpageReturnState;
        _downloadSubpageReturnState = null;
        if (state is null || state.SourcePage != LauncherPage.Downloads)
        {
            _downloadActiveTab = "游戏";
            await NavigateAsync(LauncherPage.Downloads);
            return;
        }
        _downloadActiveTab = state.DownloadTab;
        await NavigateAsync(LauncherPage.Downloads);
        RestoreScrollOffsetAfterLoad(state.ScrollOffset);
    }

}
