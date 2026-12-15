using System.IO;
using System.Windows;
using ChocoMochaLauncher.AI;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using ChocoMochaLauncher.Services.Java;
using ChocoMochaLauncher.Services.Launch;

namespace ChocoMochaLauncher;

public partial class App : Application
{
    public IProfileStore ProfileStore { get; } = null!;
    public InstanceCatalog InstanceCatalog { get; } = null!;
    public IAiAssistantService AiAssistant { get; } = null!;
    public IAiContextProvider AiContextProvider { get; } = null!;
    public IAiActionDispatcher AiActionDispatcher { get; } = null!;
    public DownloadSettingsStore DownloadSettings { get; } = null!;
    public SettingsStore Settings { get; } = null!;
    public JavaManager JavaManager { get; } = null!;
    public JavaSelector JavaSelector { get; } = null!;
    public VsCodeLocator VsCodeLocator { get; } = null!;
    public MicrosoftAuthService MicrosoftAuth { get; } = null!;
    public AccountManager Accounts { get; } = null!;
    public GameLaunchService GameLauncher { get; } = null!;
    public Task DownloadSettingsReady { get; } = Task.CompletedTask;
    public DownloadTransport DownloadTransport { get; } = null!;
    public VersionCatalog VersionCatalog { get; } = null!;
    public DownloadQueue DownloadQueue { get; } = null!;
    public GameInstallService GameInstaller { get; } = null!;
    public ModpackInstaller ModpackInstaller { get; } = null!;
    public CommunityResourceInstaller CommunityInstaller { get; } = null!;
    public ModrinthCatalog ModrinthCatalog { get; } = null!;
    public CurseForgeCatalog CurseForgeCatalog { get; } = null!;
    public CommunitySearchService CommunitySearch { get; } = null!;
    public LoaderInstallService LoaderInstaller { get; } = null!;
    public CommunityImageService CommunityImages { get; } = null!;
    public LegacyMigrationResult MigrationResult { get; } = new(false, null, false);
    private Exception? _bootstrapError;

    public App()
    {
        InitializeComponent();
        ThemeManager.Apply(Resources, AppearanceSettings.Defaults());
        try
        {
            LauncherPaths.EnsureDirectories();
            // Preserve pre-3.5 AppData migration source directory name for existing users.
            var legacyDataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChocoMinecraftLauncher");
            MigrationResult = LegacyDataMigrator.MigrateIfNeeded(
                LauncherPaths.ConfigDirectory,
                LauncherPaths.DefaultGameFolderPath,
                legacyDataDirectory);

            ProfileStore = new JsonProfileStore(LauncherPaths.LegacyProfilesPath, readOnly: true);
            var libraryStore = new JsonInstanceLibraryStore(LauncherPaths.LibraryPath, LauncherPaths.LegacyProfilesPath);
            Settings = new SettingsStore(LauncherPaths.SettingsPath);
            InstanceCatalog = new InstanceCatalog(libraryStore, new InstanceScanner(), Settings);
            DownloadSettings = new DownloadSettingsStore(Settings, LauncherPaths.SettingsPath);
            DownloadSettingsReady = DownloadSettings.LoadAsync();
            JavaManager = new JavaManager(Settings);
            JavaSelector = new JavaSelector(JavaManager);
            VsCodeLocator = new VsCodeLocator(Settings);
            MicrosoftAuth = new MicrosoftAuthService();
            Accounts = new AccountManager(Settings, MicrosoftAuth);
            DownloadTransport = new DownloadTransport(LauncherPaths.DownloadLogPath);
            GameLauncher = new GameLaunchService(InstanceCatalog, JavaManager, DownloadTransport, DownloadSettings, launcherSettings: Settings);
            VersionCatalog = new VersionCatalog(DownloadTransport, DownloadSettings, Path.Combine(LauncherPaths.MetadataCacheDirectory, "mojang"));
            DownloadQueue = new DownloadQueue(LauncherPaths.DownloadLogPath, LauncherPaths.DownloadTasksPath);
            GameInstaller = new GameInstallService(VersionCatalog, DownloadTransport, DownloadSettings, InstanceCatalog, DownloadQueue, JavaSelector);
            LoaderInstaller = new LoaderInstallService(VersionCatalog, DownloadTransport, DownloadSettings, GameInstaller, InstanceCatalog, DownloadQueue, JavaSelector);
            ModrinthCatalog = new ModrinthCatalog(DownloadTransport, DownloadSettings);
            CurseForgeCatalog = new CurseForgeCatalog(DownloadSettings);
            ModpackInstaller = new ModpackInstaller(VersionCatalog, GameInstaller, InstanceCatalog, DownloadTransport, DownloadSettings, LoaderInstaller, CurseForgeCatalog);
            CommunityInstaller = new CommunityResourceInstaller(DownloadTransport, DownloadSettings);
            DownloadQueue.RegisterOperationFactory(CreatePersistedDownloadOperation);
            CommunitySearch = new CommunitySearchService(ModrinthCatalog, CurseForgeCatalog);
            CommunityImages = new CommunityImageService(LauncherPaths.ImageCacheDirectory);
            AiAssistant = new UnavailableAiAssistantService();
            AiContextProvider = new LocalAiContextProvider(ProfileStore);
            AiActionDispatcher = new UnavailableAiActionDispatcher();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            _bootstrapError = exception;
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (_bootstrapError is not null)
        {
            MessageBox.Show(
                $"无法创建便携目录：\n{_bootstrapError.Message}\n\n启动器根目录：{LauncherPaths.LauncherRoot}\n请把启动器放到有写入权限的文件夹，或检查磁盘是否只读。",
                "无法创建便携目录", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        base.OnStartup(e);
        _ = Task.Run(async () =>
        {
            try
            {
                await DownloadSettingsReady;
                DownloadQueue.SetMaxConcurrency(Settings.Launcher.MaxConcurrentDownloads);
                await DownloadQueue.LoadPersistedTasksAsync();
                JavaManager.ReloadFromSettings();
                VsCodeLocator.ReloadManualFromSettings();
                var javaTask = JavaManager.ScanJavaAsync();
                var vsCodeTask = VsCodeLocator.DetectAsync();
                await Task.WhenAll(javaTask, vsCodeTask);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        });
        if (MainWindow is null)
        {
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { DownloadQueue?.FlushPersistenceAsync().GetAwaiter().GetResult(); }
        catch { }
        try { MicrosoftAuth?.Dispose(); }
        catch { }
        base.OnExit(e);
    }

    private Func<DownloadQueueContext, Task>? CreatePersistedDownloadOperation(PersistedDownloadSpec spec)
    {
        return spec.Kind switch
        {
            "CommunityDownloadOnly" => async context =>
            {
                context.SetState(DownloadTaskState.Downloading);
                await CommunityInstaller.DownloadOnlyAsync(
                    spec.File,
                    spec.Destination,
                    spec.ResourceType,
                    spec.DisplayTitle,
                    context.Report,
                    context.CancellationToken);
                context.SetState(DownloadTaskState.Completed);
            },
            "CommunityInstall" => async context =>
            {
                context.SetState(DownloadTaskState.Installing);
                await CommunityInstaller.InstallAsync(
                    spec.File,
                    spec.Destination,
                    spec.ResourceType,
                    spec.DisplayTitle,
                    spec.WorldName,
                    context.Report,
                    context.CancellationToken);
                context.SetState(DownloadTaskState.Completed);
            },
            _ => null
        };
    }
}
