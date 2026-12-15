using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using Microsoft.Win32;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private const string MoonIconData = "M21 12.79A9 9 0 1 1 11.21 3A7 7 0 0 0 21 12.79Z";
    private const string SunIconData = "M12 7A5 5 0 1 0 12 17A5 5 0 1 0 12 7ZM12 1V3M12 21V23M4.22 4.22L5.64 5.64M18.36 18.36L19.78 19.78M1 12H3M21 12H23M4.22 19.78L5.64 18.36M18.36 5.64L19.78 4.22";

    private BackdropApplyResult _backdropStatus = new(false, SurfaceMaterial.Acrylic, "正在初始化窗口材质…");
    private CancellationTokenSource? _wallpaperLoadCancellation;
    private DispatcherTimer? _wallpaperBlurDebounceTimer;
    private DispatcherTimer? _appearanceSaveDebounceTimer;
    private string? _wallpaperError;
    private bool _hasActiveWallpaper;
    private bool _systemPreferenceHooked;
    private AppearanceSettings _activeAppearance = AppearanceSettings.Defaults();

    private void InitializeAppearanceSurface()
    {
        var noiseBrush = new ImageBrush(BackdropImageService.GetNoiseTile())
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 128, 128),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        noiseBrush.Freeze();
        NoiseOverlayLayer.Fill = noiseBrush;

        _activeAppearance = _services.Settings.Appearance.Clone();
        _activeAppearance.Normalize();
        ApplyAppearanceCore(_activeAppearance, reloadWallpaper: false, refreshCurrentPage: false);

        if (!_systemPreferenceHooked)
        {
            SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;
            _systemPreferenceHooked = true;
            Closed += (_, _) =>
            {
                if (_systemPreferenceHooked)
                {
                    SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged;
                    _systemPreferenceHooked = false;
                }
                _wallpaperLoadCancellation?.Cancel();
                _wallpaperLoadCancellation?.Dispose();
                _wallpaperBlurDebounceTimer?.Stop();
                _appearanceSaveDebounceTimer?.Stop();
            };
        }
    }

    private void OnSystemUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs args)
    {
        if (args.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Desktop))
            return;

        Dispatcher.BeginInvoke(() =>
        {
            var shouldRefreshPage = _activeAppearance.Theme == LauncherThemeMode.System;
            ApplyAppearanceCore(_activeAppearance, reloadWallpaper: false, refreshCurrentPage: shouldRefreshPage);
        }, DispatcherPriority.Background);
    }

    private void ApplyAppearanceFromStoreOnStartup()
    {
        _activeAppearance = _services.Settings.Appearance.Clone();
        _activeAppearance.Normalize();
        ApplyAppearanceCore(_activeAppearance, reloadWallpaper: true, refreshCurrentPage: false);
    }

    private void ApplyAppearanceCore(AppearanceSettings settings, bool reloadWallpaper, bool refreshCurrentPage)
    {
        var normalized = settings.Clone();
        normalized.Normalize();
        _activeAppearance = normalized;

        var wantsWallpaper = normalized.Material != SurfaceMaterial.Solid && !string.IsNullOrWhiteSpace(normalized.BackgroundImagePath);
        var hasVisibleWallpaper = wantsWallpaper && WallpaperLayer.Source is not null && !reloadWallpaper;
        if (!wantsWallpaper)
        {
            _wallpaperLoadCancellation?.Cancel();
            WallpaperLayer.Source = null;
            WallpaperLayer.Visibility = Visibility.Collapsed;
            _wallpaperError = null;
            _hasActiveWallpaper = false;
            hasVisibleWallpaper = false;
        }
        else if (WallpaperLayer.Source is not null)
        {
            WallpaperLayer.Opacity = normalized.BackgroundImageOpacity;
            WallpaperLayer.Visibility = Visibility.Visible;
            _hasActiveWallpaper = true;
            hasVisibleWallpaper = true;
        }

        var themeState = ThemeManager.Apply(Application.Current.Resources, normalized, hasVisibleWallpaper);
        _backdropStatus = WindowBackdropService.Apply(this, themeState.Material, themeState.IsDark, themeState.SolidWindowColor);

        AmbientGlowLayer.Visibility = themeState.ShowAmbientGlow ? Visibility.Visible : Visibility.Collapsed;
        NoiseOverlayLayer.Opacity = themeState.NoiseOpacity;
        NoiseOverlayLayer.Visibility = themeState.NoiseOpacity > 0 ? Visibility.Visible : Visibility.Collapsed;

        UpdateThemeToggleChrome(themeState.IsDark);
        UpdateDownloadTasksButton();

        if (reloadWallpaper && wantsWallpaper)
        {
            _ = LoadWallpaperAsync(normalized.BackgroundImagePath!, normalized.BackgroundBlurRadius, normalized.BackgroundImageOpacity);
        }

        if (refreshCurrentPage)
        {
            RefreshCurrentPageForTheme();
        }
    }

    private async Task LoadWallpaperAsync(string path, double blurRadius, double opacity)
    {
        _wallpaperLoadCancellation?.Cancel();
        _wallpaperLoadCancellation?.Dispose();
        var cts = new CancellationTokenSource();
        _wallpaperLoadCancellation = cts;

        try
        {
            var result = await BackdropImageService.LoadBlurredWallpaperAsync(path, blurRadius, cts.Token);
            if (cts.IsCancellationRequested || _activeAppearance.Material == SurfaceMaterial.Solid)
                return;

            _wallpaperError = result.ErrorMessage;
            if (result.Bitmap is not null)
            {
                WallpaperLayer.Source = result.Bitmap;
                WallpaperLayer.Opacity = opacity;
                WallpaperLayer.Visibility = Visibility.Visible;
                if (!_hasActiveWallpaper)
                {
                    _hasActiveWallpaper = true;
                    ThemeManager.Apply(Application.Current.Resources, _activeAppearance, hasActiveWallpaper: true);
                }
            }
            else
            {
                WallpaperLayer.Source = null;
                WallpaperLayer.Visibility = Visibility.Collapsed;
                if (_hasActiveWallpaper)
                {
                    _hasActiveWallpaper = false;
                    ThemeManager.Apply(Application.Current.Resources, _activeAppearance, hasActiveWallpaper: false);
                }
            }

            if (_currentPage == LauncherPage.Settings && _settingsSection == SettingsSection.Appearance && _settingsContentHost is not null)
            {
                UpdateAppearanceWallpaperStatusUi();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void UpdateThemeToggleChrome(bool isDark)
    {
        if (ThemeToggleButton is null || ThemeToggleIcon is null) return;
        ThemeToggleIcon.Data = Geometry.Parse(isDark ? SunIconData : MoonIconData);
        var tooltip = isDark ? "切换到浅色外观（暖奶霜）" : "切换到深色外观（烟熏可可）";
        ThemeToggleButton.ToolTip = tooltip;
        AutomationProperties.SetName(ThemeToggleButton, tooltip);
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var currentlyDark = WindowBackdropService.ResolveIsDarkTheme(_activeAppearance.Theme);
        var next = _activeAppearance.Clone();
        next.Theme = currentlyDark ? LauncherThemeMode.Light : LauncherThemeMode.Dark;
        ApplyAppearanceCore(next, reloadWallpaper: false, refreshCurrentPage: true);
        _ = SaveAppearanceSafelyAsync(next);
    }

    private void RefreshCurrentPageForTheme()
    {
        if (_currentPage == LauncherPage.Settings)
        {
            var previousOffset = _settingsPageScrollViewer?.VerticalOffset ?? 0;
            PageHost.Content = BuildSettingsPage();
            if (previousOffset > 0)
            {
                Dispatcher.BeginInvoke(() => _settingsPageScrollViewer?.ScrollToVerticalOffset(previousOffset), DispatcherPriority.Loaded);
            }
            return;
        }

        _ = NavigateAsync(_currentPage, clearDownloadTasksReturn: false);
    }

    private async Task SaveAppearanceSafelyAsync(AppearanceSettings snapshot)
    {
        try
        {
            await _services.Settings.SaveAppearanceAsync(snapshot);
        }
        catch (Exception exception)
        {
            ShowToast($"保存外观设置失败：{exception.Message}", BannerTone.Danger);
        }
    }

    private void ScheduleDebouncedAppearanceSave()
    {
        _appearanceSaveDebounceTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _appearanceSaveDebounceTimer.Stop();
        _appearanceSaveDebounceTimer.Tick -= OnDebouncedAppearanceSaveTick;
        _appearanceSaveDebounceTimer.Tick += OnDebouncedAppearanceSaveTick;
        _appearanceSaveDebounceTimer.Start();
    }

    private void OnDebouncedAppearanceSaveTick(object? sender, EventArgs e)
    {
        _appearanceSaveDebounceTimer?.Stop();
        _ = SaveAppearanceSafelyAsync(_activeAppearance.Clone());
    }

    private void ScheduleDebouncedWallpaperBlur(string path, double blurRadius, double opacity)
    {
        _wallpaperBlurDebounceTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _wallpaperBlurDebounceTimer.Stop();
        _wallpaperBlurDebounceTimer.Tick -= OnDebouncedWallpaperBlurTick;
        _wallpaperBlurDebounceTimer.Tick += OnDebouncedWallpaperBlurTick;
        _wallpaperBlurDebounceTimer.Tag = (path, blurRadius, opacity);
        _wallpaperBlurDebounceTimer.Start();
    }

    private void OnDebouncedWallpaperBlurTick(object? sender, EventArgs e)
    {
        _wallpaperBlurDebounceTimer?.Stop();
        if (_wallpaperBlurDebounceTimer?.Tag is ValueTuple<string, double, double> job)
        {
            _ = LoadWallpaperAsync(job.Item1, job.Item2, job.Item3);
        }
    }

    private TextBlock? _appearanceWallpaperPathText;
    private Border? _appearanceWallpaperBadgeHost;

    private void UpdateAppearanceWallpaperStatusUi()
    {
        if (_appearanceWallpaperPathText is not null)
        {
            if (string.IsNullOrWhiteSpace(_activeAppearance.BackgroundImagePath))
            {
                _appearanceWallpaperPathText.Text = "未选择背景图（当前仅使用系统毛玻璃与暖色氛围光晕）";
                _appearanceWallpaperPathText.Foreground = (Brush)FindResource("BrushTextSecondary");
            }
            else if (!string.IsNullOrWhiteSpace(_wallpaperError))
            {
                _appearanceWallpaperPathText.Text = _wallpaperError;
                _appearanceWallpaperPathText.Foreground = (Brush)FindResource("BrushDanger");
            }
            else
            {
                _appearanceWallpaperPathText.Text = $"{Path.GetFileName(_activeAppearance.BackgroundImagePath)} · {_activeAppearance.BackgroundImagePath}";
                _appearanceWallpaperPathText.Foreground = (Brush)FindResource("BrushTextSecondary");
            }
        }

        if (_appearanceWallpaperBadgeHost is not null)
        {
            _appearanceWallpaperBadgeHost.Child = string.IsNullOrWhiteSpace(_activeAppearance.BackgroundImagePath)
                ? BadgeControls.Neutral("未启用")
                : !string.IsNullOrWhiteSpace(_wallpaperError)
                    ? BadgeControls.Danger("读取失败")
                    : _activeAppearance.Material == SurfaceMaterial.Solid
                        ? BadgeControls.Warning("纯色模式下暂停")
                        : BadgeControls.Success("已加载");
        }
    }

    private UIElement BuildAppearanceSettingsSection()
    {
        var current = _activeAppearance;
        var isDark = WindowBackdropService.ResolveIsDarkTheme(current.Theme);
        var isGlass = current.Material != SurfaceMaterial.Solid;

        var content = NewPageContent();

        var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.Children.Add(TextSingle("外观", 24, FontWeights.SemiBold, "BrushTextPrimary"));
        var reset = ActionButton("恢复默认", "SecondaryButton", async (_, _) =>
        {
            var defaults = AppearanceSettings.Defaults();
            ApplyAppearanceCore(defaults, reloadWallpaper: true, refreshCurrentPage: true);
            await SaveAppearanceSafelyAsync(defaults);
            ShowToast("外观设置已恢复默认（暖奶霜 · 亚克力毛玻璃）");
        });
        Grid.SetColumn(reset, 1);
        heading.Children.Add(reset);
        content.Children.Add(heading);

        // Live preview card
        content.Children.Add(BuildAppearancePreviewCard(current, isDark));

        // Theme & surface material card
        var surfaceStack = new StackPanel();
        surfaceStack.Children.Add(TextSingle("色彩主题", 15, FontWeights.SemiBold, "BrushTextPrimary"));
        surfaceStack.Children.Add(TextMulti("支持浅色「暖奶霜」、深色「烟熏可可」两套完整配色，也可自动跟随 Windows 主题。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 12)));

        var themeGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var lightCard = AppearanceOptionCard(
            "暖奶霜",
            "浅色柔和磨砂",
            selected: current.Theme == LauncherThemeMode.Light,
            swatchA: Color.FromRgb(0xFB, 0xF2, 0xE3),
            swatchB: Color.FromRgb(0x33, 0x21, 0x1A),
            swatchAccent: Color.FromRgb(0xF0, 0x8A, 0x24),
            onClick: () => SelectLauncherThemeMode(LauncherThemeMode.Light));
        var darkCard = AppearanceOptionCard(
            "烟熏可可",
            "深色暖咖发光",
            selected: current.Theme == LauncherThemeMode.Dark,
            swatchA: Color.FromRgb(0x26, 0x19, 0x12),
            swatchB: Color.FromRgb(0x12, 0x0B, 0x08),
            swatchAccent: Color.FromRgb(0xF4, 0x95, 0x35),
            onClick: () => SelectLauncherThemeMode(LauncherThemeMode.Dark));
        var systemCard = AppearanceOptionCard(
            "跟随系统",
            isDark ? "当前：深色" : "当前：浅色",
            selected: current.Theme == LauncherThemeMode.System,
            swatchA: Color.FromRgb(0xFB, 0xF2, 0xE3),
            swatchB: Color.FromRgb(0x26, 0x19, 0x12),
            swatchAccent: Color.FromRgb(0xF0, 0x8A, 0x24),
            onClick: () => SelectLauncherThemeMode(LauncherThemeMode.System));

        Grid.SetColumn(lightCard, 0);
        Grid.SetColumn(darkCard, 2);
        Grid.SetColumn(systemCard, 4);
        themeGrid.Children.Add(lightCard);
        themeGrid.Children.Add(darkCard);
        themeGrid.Children.Add(systemCard);
        surfaceStack.Children.Add(themeGrid);

        surfaceStack.Children.Add(TextSingle("窗口材质", 15, FontWeights.SemiBold, "BrushTextPrimary"));
        surfaceStack.Children.Add(TextMulti("通过 Windows DWM 原生合成实现毛玻璃，保留原生缩放/最小化动画与高帧率滚动。", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 12)));

        var materialGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        materialGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        materialGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        materialGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        materialGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        materialGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var acrylicCard = AppearanceOptionCard(
            "亚克力毛玻璃",
            "透出桌面 · 推荐",
            selected: current.Material == SurfaceMaterial.Acrylic,
            swatchA: Color.FromArgb(0xB8, 0x7A, 0xB2, 0xE8),
            swatchB: Color.FromArgb(0xC8, 0xF4, 0x95, 0x35),
            swatchAccent: isDark ? Color.FromRgb(0x3B, 0x2A, 0x20) : Color.FromRgb(0xFF, 0xF8, 0xEE),
            onClick: () => SelectSurfaceMaterial(SurfaceMaterial.Acrylic));
        var micaCard = AppearanceOptionCard(
            "云母柔雾",
            "柔和采色 Win11",
            selected: current.Material == SurfaceMaterial.Mica,
            swatchA: isDark ? Color.FromRgb(0x3B, 0x34, 0x3A) : Color.FromRgb(0xDF, 0xD8, 0xCE),
            swatchB: isDark ? Color.FromRgb(0x4E, 0x3B, 0x30) : Color.FromRgb(0xEB, 0xD5, 0xBC),
            swatchAccent: Color.FromRgb(0xF0, 0x8A, 0x24),
            onClick: () => SelectSurfaceMaterial(SurfaceMaterial.Mica));
        var solidCard = AppearanceOptionCard(
            "经典纯色",
            "不透明高对比",
            selected: current.Material == SurfaceMaterial.Solid,
            swatchA: isDark ? Color.FromRgb(0x2B, 0x1E, 0x16) : Color.FromRgb(0xFB, 0xF0, 0xDF),
            swatchB: isDark ? Color.FromRgb(0x16, 0x0E, 0x0A) : Color.FromRgb(0x3B, 0x26, 0x1B),
            swatchAccent: isDark ? Color.FromRgb(0x70, 0x52, 0x3E) : Color.FromRgb(0xD8, 0xBD, 0x9B),
            onClick: () => SelectSurfaceMaterial(SurfaceMaterial.Solid));

        Grid.SetColumn(acrylicCard, 0);
        Grid.SetColumn(micaCard, 2);
        Grid.SetColumn(solidCard, 4);
        materialGrid.Children.Add(acrylicCard);
        materialGrid.Children.Add(micaCard);
        materialGrid.Children.Add(solidCard);
        surfaceStack.Children.Add(materialGrid);

        // Glass opacity slider
        var opacityValueText = TextSingle($"{Math.Round(current.GlassOpacity * 100):F0}%", 13, FontWeights.SemiBold, "BrushOrange700");
        var opacitySlider = new Slider
        {
            Minimum = AppearanceSettings.MinGlassOpacity * 100,
            Maximum = AppearanceSettings.MaxGlassOpacity * 100,
            Value = Math.Round(current.GlassOpacity * 100),
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            IsEnabled = isGlass
        };
        AutomationProperties.SetName(opacitySlider, "玻璃不透明度");
        opacitySlider.ValueChanged += (_, args) =>
        {
            var nextOpacity = Math.Round(args.NewValue / 100d, 2);
            opacityValueText.Text = $"{Math.Round(nextOpacity * 100):F0}%";
            if (Math.Abs(nextOpacity - _activeAppearance.GlassOpacity) < 0.005) return;
            var next = _activeAppearance.Clone();
            next.GlassOpacity = nextOpacity;
            ApplyAppearanceCore(next, reloadWallpaper: false, refreshCurrentPage: false);
            ScheduleDebouncedAppearanceSave();
        };
        surfaceStack.Children.Add(SliderSettingRow(
            "玻璃不透明度",
            isGlass ? "桌面壁纸较花哨时适当调高，可显著增强文字可读性。" : "切换到「亚克力毛玻璃」或「云母柔雾」后可调节。",
            opacityValueText,
            opacitySlider,
            new Thickness(0, 0, 0, 16)));

        // Ambient warm glow toggle
        var glowCheck = new CheckBox
        {
            Content = "叠加暖色氛围光晕（在右侧画布底层增加柔和焦糖径向光斑）",
            Style = (Style)FindResource("ChocoCheckBox"),
            IsChecked = current.ShowAmbientGlow,
            IsEnabled = isGlass
        };
        glowCheck.Checked += (_, _) => ToggleAmbientGlow(true);
        glowCheck.Unchecked += (_, _) => ToggleAmbientGlow(false);
        surfaceStack.Children.Add(glowCheck);

        content.Children.Add(Card(surfaceStack, new Thickness(20), new Thickness(0, 0, 0, 16)));

        // Optional custom background image card
        var bgStack = new StackPanel();
        var bgHeader = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        bgHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bgHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bgTitleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        bgTitleLine.Children.Add(TextSingle("自定义背景图（可选）", 15, FontWeights.SemiBold, "BrushTextPrimary"));
        _appearanceWallpaperBadgeHost = new Border { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        bgTitleLine.Children.Add(_appearanceWallpaperBadgeHost);
        bgHeader.Children.Add(bgTitleLine);

        var bgActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var chooseBg = ActionButton("选择图片…", "SecondaryButton", (_, _) => ChooseWallpaperImage());
        chooseBg.Height = 36;
        chooseBg.Padding = new Thickness(14, 0, 14, 0);
        bgActions.Children.Add(chooseBg);

        var clearBg = ActionButton("清除", "SecondaryButton", (_, _) => ClearWallpaperImage(), new Thickness(8, 0, 0, 0));
        clearBg.Height = 36;
        clearBg.Padding = new Thickness(14, 0, 14, 0);
        clearBg.IsEnabled = !string.IsNullOrWhiteSpace(current.BackgroundImagePath);
        bgActions.Children.Add(clearBg);
        Grid.SetColumn(bgActions, 1);
        bgHeader.Children.Add(bgActions);
        bgStack.Children.Add(bgHeader);

        _appearanceWallpaperPathText = TextSingle(string.Empty, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 16));
        bgStack.Children.Add(_appearanceWallpaperPathText);
        UpdateAppearanceWallpaperStatusUi();

        var hasWallpaperPath = isGlass && !string.IsNullOrWhiteSpace(current.BackgroundImagePath);

        var blurValueText = TextSingle($"{current.BackgroundBlurRadius:F0} px", 13, FontWeights.SemiBold, "BrushOrange700");
        var blurSlider = new Slider
        {
            Minimum = AppearanceSettings.MinBackgroundBlur,
            Maximum = AppearanceSettings.MaxBackgroundBlur,
            Value = Math.Round(current.BackgroundBlurRadius),
            TickFrequency = 2,
            IsSnapToTickEnabled = true,
            IsEnabled = hasWallpaperPath
        };
        AutomationProperties.SetName(blurSlider, "背景模糊度");
        blurSlider.ValueChanged += (_, args) =>
        {
            var nextBlur = Math.Round(args.NewValue);
            blurValueText.Text = $"{nextBlur:F0} px";
            if (Math.Abs(nextBlur - _activeAppearance.BackgroundBlurRadius) < 0.5) return;
            var next = _activeAppearance.Clone();
            next.BackgroundBlurRadius = nextBlur;
            _activeAppearance = next;
            if (!string.IsNullOrWhiteSpace(next.BackgroundImagePath) && next.Material != SurfaceMaterial.Solid)
            {
                ScheduleDebouncedWallpaperBlur(next.BackgroundImagePath, next.BackgroundBlurRadius, next.BackgroundImageOpacity);
            }
            ScheduleDebouncedAppearanceSave();
        };
        bgStack.Children.Add(SliderSettingRow(
            "背景模糊度",
            "由 SkiaSharp 在后台一次性预模糊并缓存，不会拖慢 Mod 列表滚动。",
            blurValueText,
            blurSlider,
            new Thickness(0, 0, 0, 16)));

        var bgOpacityValueText = TextSingle($"{Math.Round(current.BackgroundImageOpacity * 100):F0}%", 13, FontWeights.SemiBold, "BrushOrange700");
        var bgOpacitySlider = new Slider
        {
            Minimum = AppearanceSettings.MinBackgroundImageOpacity * 100,
            Maximum = AppearanceSettings.MaxBackgroundImageOpacity * 100,
            Value = Math.Round(current.BackgroundImageOpacity * 100),
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            IsEnabled = hasWallpaperPath
        };
        AutomationProperties.SetName(bgOpacitySlider, "背景显色强度");
        bgOpacitySlider.ValueChanged += (_, args) =>
        {
            var nextAlpha = Math.Round(args.NewValue / 100d, 2);
            bgOpacityValueText.Text = $"{Math.Round(nextAlpha * 100):F0}%";
            if (Math.Abs(nextAlpha - _activeAppearance.BackgroundImageOpacity) < 0.005) return;
            var next = _activeAppearance.Clone();
            next.BackgroundImageOpacity = nextAlpha;
            _activeAppearance = next;
            if (WallpaperLayer.Source is not null && next.Material != SurfaceMaterial.Solid)
            {
                WallpaperLayer.Opacity = nextAlpha;
            }
            ScheduleDebouncedAppearanceSave();
        };
        bgStack.Children.Add(SliderSettingRow(
            "背景显色强度",
            "控制背景图透过毛玻璃层的可见比例，推荐 30%–55%。",
            bgOpacityValueText,
            bgOpacitySlider,
            new Thickness(0)));

        content.Children.Add(Card(bgStack, new Thickness(20)));
        content.Children.Add(TextMulti(
            "提示：右上角标题栏也提供了一键明暗切换按钮；所有外观修改立即生效并保存在便携配置目录中。",
            12, FontWeights.Normal, "BrushTextSecondary", new Thickness(4, 10, 0, 0)));

        return content;
    }

    private Border BuildAppearancePreviewCard(AppearanceSettings settings, bool isDark)
    {
        var themeLabel = settings.Theme switch
        {
            LauncherThemeMode.Dark => "烟熏可可（深色）",
            LauncherThemeMode.Light => "暖奶霜（浅色）",
            _ => isDark ? "跟随系统（当前深色）" : "跟随系统（当前浅色）"
        };
        var materialLabel = settings.Material switch
        {
            SurfaceMaterial.Acrylic => "亚克力毛玻璃",
            SurfaceMaterial.Mica => "云母柔雾",
            _ => "经典纯色"
        };

        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(188) });

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        badgeRow.Children.Add(BadgeControls.Orange($"{themeLabel} · {materialLabel}"));
        info.Children.Add(badgeRow);
        info.Children.Add(TextSingle("当前窗口材质状态", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        info.Children.Add(TextMulti(_backdropStatus.StatusText, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        layout.Children.Add(info);

        // Mini schematic window preview
        var miniWindow = new Border
        {
            Height = 82,
            CornerRadius = new CornerRadius(12),
            Background = (Brush)FindResource("BrushCanvasOverlay"),
            BorderBrush = (Brush)FindResource("BrushHeroBorder"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };
        var miniGrid = new Grid();
        miniGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
        miniGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var miniSide = new Border
        {
            Background = (Brush)FindResource("SidebarGradient"),
            CornerRadius = new CornerRadius(11, 0, 0, 11),
            Padding = new Thickness(7, 9, 7, 7)
        };
        var miniNav = new StackPanel();
        miniNav.Children.Add(new Border { Height = 9, CornerRadius = new CornerRadius(4), Background = (Brush)FindResource("PrimaryGradient"), Margin = new Thickness(0, 0, 0, 5) });
        miniNav.Children.Add(new Border { Height = 6, Width = 28, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = (Brush)FindResource("BrushSidebarHover"), Margin = new Thickness(0, 0, 0, 4) });
        miniNav.Children.Add(new Border { Height = 6, Width = 22, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = (Brush)FindResource("BrushSidebarHover") });
        miniSide.Child = miniNav;
        miniGrid.Children.Add(miniSide);

        var miniBody = new StackPanel { Margin = new Thickness(8, 8, 8, 7) };
        miniBody.Children.Add(new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(7),
            Background = (Brush)FindResource("HeroGradient"),
            BorderBrush = (Brush)FindResource("BrushHeroBorder"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 5),
            Padding = new Thickness(6, 4, 6, 4),
            Child = new Border { Width = 34, Height = 7, CornerRadius = new CornerRadius(3.5), Background = (Brush)FindResource("PrimaryGradient"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom }
        });
        var miniCards = new Grid();
        miniCards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        miniCards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        miniCards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var miniLeft = new Border { Height = 23, CornerRadius = new CornerRadius(6), Background = (Brush)FindResource("BrushCream50"), BorderBrush = (Brush)FindResource("BrushCardBorder"), BorderThickness = new Thickness(1) };
        var miniRight = new Border { Height = 23, CornerRadius = new CornerRadius(6), Background = (Brush)FindResource("BrushOrange100"), BorderBrush = (Brush)FindResource("BrushCardBorder"), BorderThickness = new Thickness(1) };
        Grid.SetColumn(miniRight, 2);
        miniCards.Children.Add(miniLeft);
        miniCards.Children.Add(miniRight);
        miniBody.Children.Add(miniCards);
        Grid.SetColumn(miniBody, 1);
        miniGrid.Children.Add(miniBody);
        miniWindow.Child = miniGrid;

        Grid.SetColumn(miniWindow, 2);
        layout.Children.Add(miniWindow);

        return new Border
        {
            Background = (Brush)FindResource("HeroGradient"),
            BorderBrush = (Brush)FindResource("BrushHeroBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 14),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("ShadowCard"),
            Child = layout
        };
    }

    private Button AppearanceOptionCard(
        string title,
        string subtitle,
        bool selected,
        Color swatchA,
        Color swatchB,
        Color swatchAccent,
        Action onClick)
    {
        var swatchRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        swatchRow.Children.Add(MakeSwatchDot(swatchA, isFirst: true));
        swatchRow.Children.Add(MakeSwatchDot(swatchB, isFirst: false));
        swatchRow.Children.Add(MakeSwatchDot(swatchAccent, isFirst: false));

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.Children.Add(swatchRow);
        if (selected)
        {
            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = (Brush)FindResource("BrushOrange500"),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(4, 4, 0, 0)
            };
            Grid.SetColumn(dot, 1);
            topRow.Children.Add(dot);
        }
        stack.Children.Add(topRow);
        stack.Children.Add(TextSingle(title, 14, FontWeights.SemiBold, selected ? "BrushOrange700" : "BrushTextPrimary"));
        stack.Children.Add(TextSingle(subtitle, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 2, 0, 0)));

        var button = new Button
        {
            Content = stack,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(12, 10, 12, 10),
            MinHeight = 76,
            Background = (Brush)FindResource(selected ? "BrushOrange100" : "BrushCream100"),
            BorderBrush = (Brush)FindResource(selected ? "BrushOrange500" : "BrushCardBorder"),
            BorderThickness = new Thickness(selected ? 1.5 : 1),
            Cursor = Cursors.Hand,
            ToolTip = $"{title} · {subtitle}"
        };
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) => onClick();
        return button;
    }

    private Border MakeSwatchDot(Color color, bool isFirst)
    {
        var fill = new SolidColorBrush(color);
        fill.Freeze();
        return new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = fill,
            BorderBrush = (Brush)FindResource("BrushCream400"),
            BorderThickness = new Thickness(1),
            Margin = isFirst ? new Thickness(0) : new Thickness(-5, 0, 0, 0)
        };
    }

    private UIElement SliderSettingRow(string title, string description, TextBlock valueLabel, Slider slider, Thickness margin)
    {
        var root = new StackPanel { Margin = margin };
        var top = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labelStack = new StackPanel();
        labelStack.Children.Add(TextSingle(title, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        labelStack.Children.Add(TextMulti(description, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 2, 0, 0)));
        top.Children.Add(labelStack);

        valueLabel.VerticalAlignment = VerticalAlignment.Center;
        valueLabel.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(valueLabel, 1);
        top.Children.Add(valueLabel);

        root.Children.Add(top);
        root.Children.Add(slider);
        return root;
    }

    private void SelectLauncherThemeMode(LauncherThemeMode mode)
    {
        if (_activeAppearance.Theme == mode) return;
        var next = _activeAppearance.Clone();
        next.Theme = mode;
        ApplyAppearanceCore(next, reloadWallpaper: false, refreshCurrentPage: true);
        _ = SaveAppearanceSafelyAsync(next);
    }

    private void SelectSurfaceMaterial(SurfaceMaterial material)
    {
        if (_activeAppearance.Material == material) return;
        var next = _activeAppearance.Clone();
        next.Material = material;
        var reloadWallpaper = material != SurfaceMaterial.Solid && !string.IsNullOrWhiteSpace(next.BackgroundImagePath) && WallpaperLayer.Source is null;
        ApplyAppearanceCore(next, reloadWallpaper: reloadWallpaper, refreshCurrentPage: true);
        _ = SaveAppearanceSafelyAsync(next);
    }

    private void ToggleAmbientGlow(bool enabled)
    {
        if (_activeAppearance.ShowAmbientGlow == enabled) return;
        var next = _activeAppearance.Clone();
        next.ShowAmbientGlow = enabled;
        ApplyAppearanceCore(next, reloadWallpaper: false, refreshCurrentPage: false);
        _ = SaveAppearanceSafelyAsync(next);
    }

    private void ChooseWallpaperImage()
    {
        var picker = new OpenFileDialog
        {
            Title = "选择启动器背景图片",
            Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (picker.ShowDialog(this) != true || string.IsNullOrWhiteSpace(picker.FileName))
            return;

        var next = _activeAppearance.Clone();
        next.BackgroundImagePath = picker.FileName;
        if (next.Material == SurfaceMaterial.Solid)
        {
            next.Material = SurfaceMaterial.Acrylic;
            ShowToast("已自动切换到亚克力毛玻璃以展示背景图");
        }
        ApplyAppearanceCore(next, reloadWallpaper: true, refreshCurrentPage: true);
        _ = SaveAppearanceSafelyAsync(next);
    }

    private void ClearWallpaperImage()
    {
        var next = _activeAppearance.Clone();
        next.BackgroundImagePath = null;
        BackdropImageService.ClearCache();
        ApplyAppearanceCore(next, reloadWallpaper: false, refreshCurrentPage: true);
        _ = SaveAppearanceSafelyAsync(next);
        ShowToast("已清除自定义背景图");
    }
}
