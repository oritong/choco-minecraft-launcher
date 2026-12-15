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
using BadgeControls = ChocoMochaLauncher.Controls.Badge;

namespace ChocoMochaLauncher;

public partial class MainWindow : Window
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    private enum LauncherPage
    {
        Home,
        Instances,
        InstanceDetails,
        Downloads,
        DownloadTasks,
        GameVersionInstall,
        CommunityProjectDetails,
        Accounts,
        Settings,
        Ai,
        GameLaunch
    }

    private readonly App _services = (App)Application.Current;
    private LauncherPage _currentPage = LauncherPage.Home;
    private InstanceSortField _instanceSortField = InstanceSortField.Name;
    private bool _instanceSortDescending;
    private Guid? _instanceLibrarySelectedFolder;
    private bool _instanceLibraryShowFavorites;
    private bool _focusInstanceSearchOnLoad;
    private string _instanceLibraryQuery = string.Empty;
    private double _instanceLibraryScrollOffset;
    private IReadOnlyList<MinecraftInstance> _downloadInstances = [];
    private IReadOnlyList<GameFolder> _downloadGameFolders = [];
    private ComboBox? _downloadWorldPicker;
    private ComboBox? _downloadMinecraftFilter;
    private ComboBox? _downloadLoaderFilter;
    private ComboBox? _downloadSourceFilter;
    private ComboBox? _downloadCategoryFilter;
    private ScrollViewer? _downloadScrollViewer;
    private StackPanel? _downloadResults;
    private TextBlock? _downloadTasksSummary;
    private ProgressBar? _downloadTasksProgress;
    private StackPanel? _downloadTaskRows;
    private TextBlock? _downloadResultsStatus;
    private TextBox? _downloadCommunitySearch;
    private CommunityResourceType _downloadCommunityType;
    private CancellationTokenSource? _communitySearchCancellation;
    private CancellationTokenSource? _communityImageCancellation;
    private bool _migrationToastShown;
    private string _downloadActiveTab = "游戏";
    private int _downloadTabRenderGeneration;
    private int _navigationGeneration;
    private string? _instanceDetailKey;
    private int _instanceDetailTabIndex;
    private bool _downloadTasksDirty;
    private PageReturnState? _downloadTasksReturnState;
    private MinecraftVersionEntry? _gameVersionInstallSelection;
    private string? _gameVersionInstallInstanceName;
    private bool _gameVersionInstallNameEdited;
    private string? _gameVersionInstallLoader;
    private LoaderVersionEntry? _gameVersionInstallLoaderVersion;
    private bool _gameVersionInstallOptiFine;
    private string? _gameVersionInstallExpandedLoader;
    private bool _gameVersionInstallBusy;
    private string? _gameVersionInstallLoaderError;
    private readonly Dictionary<string, IReadOnlyList<LoaderVersionEntry>> _loaderVersionCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _expandedGameVersionCategories = [];
    private TextBlock? _gameInstallNameError;
    private TextBlock? _gameInstallTargetPath;
    private Button? _gameInstallStartButton;
    private string? _communityProjectDetailsKey;
    private CommunityProjectCard? _communityProjectDetailsSelection;
    private StackPanel? _communityResultRows;
    private StackPanel? _communityDetailsFilesPanel;
    private readonly HashSet<string> _communityLoadedKeys = new(StringComparer.OrdinalIgnoreCase);
    private ComboBox? _communityDetailsVersionFilter;
    private ComboBox? _communityDetailsLoaderFilter;
    private ComboBox? _communityDetailsSourceFilter;
    private ComboBox? _communityDetailsWorldPicker;
    private int _communitySearchOffset;
    private DownloadSubpageReturnState? _downloadSubpageReturnState;
    private bool _downloadButtonAnimationConfigured;
    private Storyboard? _downloadButtonPulseStoryboard;
    private string _downloadTaskFilter = "全部";
    private readonly Dictionary<string, Button> _downloadTaskFilterButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _downloadTabButtons = new(StringComparer.Ordinal);

    private sealed record PageReturnState(
        LauncherPage Page,
        string? InstanceKey,
        string? DownloadTab,
        int? InstanceDetailTabIndex,
        double ScrollOffset,
        string? GameVersionId = null,
        string? CommunityProjectKey = null);

    private sealed record DownloadSubpageReturnState(
        LauncherPage SourcePage,
        string DownloadTab,
        double ScrollOffset,
        string? GameVersionId,
        string? CommunityProjectKey);

    private sealed record CommunityVersionOption(string Label, string? VersionId, bool IsAll = false)
    {
        public override string ToString() => Label;
    }

    public MainWindow()
    {
        InitializeComponent();
        InitializeAppearanceSurface();
        InitializeLaunchIntegration();
        _services.DownloadQueue.Changed += DownloadQueueChanged;
        Closed += (_, _) => _services.DownloadQueue.Changed -= DownloadQueueChanged;
        UpdateDownloadTasksButton();
        Loaded += async (_, _) =>
        {
            try { await _services.DownloadSettingsReady; } catch { }
            ApplyAppearanceFromStoreOnStartup();
            UpdateSidebarAccountUi();
            await NavigateAsync(LauncherPage.Home);
        };
        StateChanged += (_, _) =>
        {
            MaximizeButton.Content = ChocoIcons.Create(WindowState == WindowState.Maximized ? ChocoIcons.Restore : ChocoIcons.Maximize, 12, 1.8);
            MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "还原" : "最大化";
        };
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is HwndSource source)
            {
                source.AddHook(WindowMessageHook);
            }
            ApplyAppearanceCore(_activeAppearance, reloadWallpaper: false, refreshCurrentPage: false);
        };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape && _currentPage == LauncherPage.DownloadTasks)
            {
                args.Handled = true;
                _ = ReturnFromDownloadTasksAsync();
            }
            else if (args.Key == Key.Escape && _currentPage is LauncherPage.GameVersionInstall or LauncherPage.CommunityProjectDetails)
            {
                args.Handled = true;
                _ = ReturnFromDownloadSubpageAsync();
            }
            else if (args.Key == Key.Escape && _currentPage == LauncherPage.GameLaunch)
            {
                args.Handled = true;
                _ = ReturnFromGameLaunchAsync();
            }
        };
        Closing += (_, args) => { if (!ConfirmCloseWithActiveWork()) args.Cancel = true; };
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmGetMinMaxInfo || lParam == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return IntPtr.Zero;
        }

        var limits = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        // Native monitor/work rectangles use physical pixels, including on secondary monitors.
        limits.MaxPosition = new NativePoint
        {
            X = monitorInfo.Work.Left - monitorInfo.Monitor.Left,
            Y = monitorInfo.Work.Top - monitorInfo.Monitor.Top
        };
        limits.MaxSize = new NativePoint
        {
            X = monitorInfo.Work.Right - monitorInfo.Work.Left,
            Y = monitorInfo.Work.Bottom - monitorInfo.Work.Top
        };
        // Handling WM_GETMINMAXINFO also replaces WPF's minimum track-size calculation.
        var dpi = VisualTreeHelper.GetDpi(this);
        limits.MinTrackSize = new NativePoint
        {
            X = Math.Max(limits.MinTrackSize.X, (int)Math.Ceiling(MinWidth * dpi.DpiScaleX)),
            Y = Math.Max(limits.MinTrackSize.Y, (int)Math.Ceiling(MinHeight * dpi.DpiScaleY))
        };
        Marshal.StructureToPtr(limits, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    private async Task NavigateAsync(LauncherPage page, bool clearDownloadTasksReturn = true)
    {
        var navigationGeneration = ++_navigationGeneration;
        if (_currentPage != page)
        {
            _communityImageCancellation?.Cancel();
            _communityImageCancellation?.Dispose();
            _communityImageCancellation = null;
        }
        if (page == LauncherPage.CommunityProjectDetails)
            _communityImageCancellation = new CancellationTokenSource();
        if (clearDownloadTasksReturn && page != LauncherPage.DownloadTasks)
        {
            _downloadTasksReturnState = null;
        }

        if (page is not LauncherPage.InstanceDetails and not LauncherPage.DownloadTasks and not LauncherPage.GameVersionInstall and not LauncherPage.CommunityProjectDetails)
        {
            _instanceDetailKey = null;
            _instanceDetailTabIndex = 0;
        }

        _currentPage = page;
        SetSelectedNavigation(page);
        SetPageHeading(page);

        try
        {
            await _services.DownloadSettingsReady;
            if (page is LauncherPage.Home or LauncherPage.Instances or LauncherPage.Downloads or LauncherPage.GameVersionInstall or LauncherPage.InstanceDetails)
                await _services.InstanceCatalog.EnsureDefaultGameFolderAsync();
            IReadOnlyList<LauncherProfile> profiles = Array.Empty<LauncherProfile>();
            if (page == LauncherPage.Ai)
            {
                try
                {
                    profiles = await _services.ProfileStore.GetAllAsync();
                }
                catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
                {
                    // The legacy metadata is optional. A damaged instances.json must not
                    // prevent the launcher from opening.
                    profiles = Array.Empty<LauncherProfile>();
                }
            }
            IReadOnlyList<MinecraftInstance> catalogInstances = Array.Empty<MinecraftInstance>();
            if (page is LauncherPage.Home or LauncherPage.Instances or LauncherPage.Downloads or LauncherPage.InstanceDetails or LauncherPage.GameVersionInstall or LauncherPage.CommunityProjectDetails)
            {
                var loadTask = _services.InstanceCatalog.LoadAsync();
                if (page == LauncherPage.Instances)
                {
                    var loadingPage = BuildInstanceLoadingPage(out var skeletonRows);
                    PageHost.Content = loadingPage;
                    if (await Task.WhenAny(loadTask, Task.Delay(300)) != loadTask && navigationGeneration == _navigationGeneration)
                        skeletonRows.Visibility = Visibility.Visible;
                }
                catalogInstances = await loadTask;
            }
            if (navigationGeneration != _navigationGeneration) return;
            PageHost.Content = page switch
            {
                LauncherPage.Home => BuildHomePage(catalogInstances),
                LauncherPage.Instances => BuildInstanceLibraryPage(catalogInstances),
                LauncherPage.Downloads => BuildDownloadsPage(),
                LauncherPage.DownloadTasks => BuildDownloadTasksPage(),
                LauncherPage.GameVersionInstall => BuildGameVersionInstallPage(),
                LauncherPage.CommunityProjectDetails => BuildCommunityProjectDetailsPage(),
                LauncherPage.InstanceDetails => BuildInstanceDetailsPage(catalogInstances.FirstOrDefault(instance => string.Equals(instance.Key, _instanceDetailKey, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("原实例已不存在。")),
                LauncherPage.Accounts => BuildAccountsPage(),
                LauncherPage.Settings => BuildSettingsPage(),
                LauncherPage.Ai => BuildAiPage(profiles),
                LauncherPage.GameLaunch => BuildGameLaunchPage(),
                _ => BuildHomePage(catalogInstances)
            };
            if (page == LauncherPage.Downloads)
            {
                await RefreshDownloadContextAsync(catalogInstances);
            }
            else if (page == LauncherPage.DownloadTasks)
            {
                var wasDirty = _downloadTasksDirty;
                _downloadTasksDirty = false;
                if (wasDirty || _downloadTaskRows is not null) RenderDownloadTaskRows();
            }
            if (!_migrationToastShown && page == LauncherPage.Instances && _services.MigrationResult.KeptLegacyGameFolder)
            {
                ShowToast("已切换到便携目录。旧游戏目录已保留为「旧版游戏目录（AppData）」，不会删除你的存档。");
                _migrationToastShown = true;
            }
            else if (!_migrationToastShown && _services.MigrationResult.Warning is { } migrationWarning)
            {
                ShowToast(migrationWarning);
                _migrationToastShown = true;
            }
        }
        catch (Exception exception)
        {
            if (navigationGeneration != _navigationGeneration) return;
            PageHost.Content = page == LauncherPage.Instances
                ? BuildInstanceLoadErrorPage(exception.Message)
                : BuildStorageErrorPage(exception.Message);
        }
    }

    private async Task RefreshDownloadContextAsync(IReadOnlyList<MinecraftInstance>? instances = null)
    {
        try
        {
            await _services.InstanceCatalog.EnsureDefaultGameFolderAsync();
            _downloadGameFolders = _services.InstanceCatalog.GetGameFolders();
            _downloadInstances = instances ?? await _services.InstanceCatalog.LoadAsync();
            await _services.InstanceCatalog.EnsureCurrentInstanceAsync(_downloadInstances);
            await ShowDownloadTabAsync(_downloadActiveTab);
        }
        catch (Exception exception) { ShowToast($"无法加载安装目标：{exception.Message}"); }
    }

    private void SetSelectedNavigation(LauncherPage page)
    {
        NavHome.Tag = page == LauncherPage.Home ? "Selected" : null;
        NavInstances.Tag = page is LauncherPage.Instances or LauncherPage.InstanceDetails or LauncherPage.GameLaunch ? "Selected" : null;
        NavDownloads.Tag = page is LauncherPage.Downloads or LauncherPage.DownloadTasks or LauncherPage.GameVersionInstall or LauncherPage.CommunityProjectDetails ? "Selected" : null;
        NavAccounts.Tag = page == LauncherPage.Accounts ? "Selected" : null;
        NavSettings.Tag = page == LauncherPage.Settings ? "Selected" : null;
        NavAi.Tag = page == LauncherPage.Ai ? "Selected" : null;
    }

    private void SetPageHeading(LauncherPage page)
    {
        (PageTitle.Text, PageSubtitle.Text) = page switch
        {
            LauncherPage.Home => ("首页", "暖暖地，开一局。"),
            LauncherPage.Instances => ("实例", "管理保存在这台设备上的实例配置。"),
            LauncherPage.Downloads => ("下载中心", "从官方清单下载游戏与社区内容，并将安装过程放进可追踪队列。"),
            LauncherPage.InstanceDetails => ("实例详情", "查看概览并调整当前实例的独立设置。"),
            LauncherPage.DownloadTasks => ("下载任务", "下载在后台继续；离开此页不会中断任务。"),
            LauncherPage.GameVersionInstall => ("安装游戏", "选择加载器与 OptiFine，创建独立实例。"),
            LauncherPage.CommunityProjectDetails => ("资源详情", "查看版本、兼容性和下载选项。"),
            LauncherPage.Accounts => ("账户", "管理离线账户与 Microsoft 正版 OAuth 登录。"),
            LauncherPage.Settings => ("设置", "调整外观、Java、下载源与查看启动器状态。"),
            LauncherPage.Ai => ("AI 助手", "接口已预留，当前没有连接模型服务。"),
            LauncherPage.GameLaunch => ("启动日志", "HMCL 启动核心实时输出与崩溃分析。"),
            _ => ("首页", "暖暖地，开一局。")
        };
    }

    private void HomeNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Home);
    private void InstancesNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Instances);
    private void DownloadsNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Downloads);
    private void AccountsNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Accounts);
    private void SettingsNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Settings);
    private void AiNav_Click(object sender, RoutedEventArgs e) => _ = NavigateAsync(LauncherPage.Ai);
    private void DownloadTasksButton_Click(object sender, RoutedEventArgs e) => _ = OpenDownloadTasksPageAsync();
    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        _focusInstanceSearchOnLoad = true;
        _ = NavigateAsync(LauncherPage.Instances);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        (WindowState == WindowState.Maximized ? (Action<Window>)SystemCommands.RestoreWindow : SystemCommands.MaximizeWindow)(this);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
