using System.IO;

namespace ChocoMochaLauncher.Services;

public static class LauncherPaths
{
    private static readonly Lazy<string> Root = new(ResolveLauncherRoot);

    public static string LauncherRoot => Root.Value;
    public static string DefaultGameFolderPath => LauncherRoot;
    public static string VersionsDirectory => Path.Combine(LauncherRoot, "versions");
    public static string ConfigDirectory => Path.Combine(LauncherRoot, "CMLConfig");
    public static string LibraryPath => Path.Combine(ConfigDirectory, "library.json");
    public static string SettingsPath => Path.Combine(ConfigDirectory, "settings.json");
    public static string LegacyProfilesPath => Path.Combine(ConfigDirectory, "instances.json");
    public static string CacheDirectory => Path.Combine(ConfigDirectory, "cache");
    public static string MetadataCacheDirectory => Path.Combine(CacheDirectory, "metadata");
    public static string ModpackCacheDirectory => Path.Combine(CacheDirectory, "modpacks");
    public static string ImageCacheDirectory => Path.Combine(CacheDirectory, "images");
    public static string LogsDirectory => Path.Combine(ConfigDirectory, "logs");
    public static string DownloadLogPath => Path.Combine(LogsDirectory, "downloads.log");
    public static string DownloadTasksPath => Path.Combine(ConfigDirectory, "download-tasks.json");
    public static string LaunchStatePath => Path.Combine(CacheDirectory, "launch-state.json");
    public static string CustomIconsDirectory => Path.Combine(ConfigDirectory, "icons");

    public static void EnsureDirectories()
    {
        EnsureDirectory(VersionsDirectory);
        EnsureDirectory(ConfigDirectory);
        EnsureDirectory(MetadataCacheDirectory);
        EnsureDirectory(ModpackCacheDirectory);
        EnsureDirectory(ImageCacheDirectory);
        EnsureDirectory(LogsDirectory);
        EnsureDirectory(CustomIconsDirectory);
    }

    private static void EnsureDirectory(string path)
    {
        try { Directory.CreateDirectory(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException($"无法创建便携目录：{path}", exception);
        }
    }

    private static string ResolveLauncherRoot()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath)
            && !Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(processPath)))
            return Path.GetFullPath(Path.GetDirectoryName(processPath)!);

        if (!string.IsNullOrWhiteSpace(AppContext.BaseDirectory))
        {
            var baseDirectory = Path.GetFullPath(AppContext.BaseDirectory);
            var root = Path.GetPathRoot(baseDirectory);
            return string.Equals(baseDirectory, root, StringComparison.OrdinalIgnoreCase)
                ? baseDirectory
                : baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        throw new InvalidOperationException("无法确定启动器根目录：Environment.ProcessPath 和 AppContext.BaseDirectory 均为空。");
    }
}
