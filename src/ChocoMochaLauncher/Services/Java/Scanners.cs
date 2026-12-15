using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Security;
using ChocoMochaLauncher.Services;

namespace ChocoMochaLauncher.Services.Java;

public static class JavaConsts
{
    public static readonly string[] ExcludeFolderNames = ["javapath", "java8path", "common files", "netease"];
    public static readonly string[] MostPossibleKeywords = ["java", "jdk", "jre", "dragonwell", "azul", "zulu", "oracle", "open", "amazon", "corretto", "eclipse", "temurin", "hotspot", "semeru", "kona", "bellsoft"];
    public static readonly string[] PossibleKeywords = ["environment", "env", "runtime", "x86_64", "amd64", "arm64", "x64", "pcl", "hmcl", "baka", "minecraft"];
    public static readonly string[] AllKeywords = PossibleKeywords.Concat(MostPossibleKeywords).ToArray();
}

public sealed class RegistryJavaScanner : IJavaScanner
{
    public Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<string>>(() =>
    {
        var result = new List<string>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                foreach (var root in new[] { @"SOFTWARE\JavaSoft\Java Development Kit", @"SOFTWARE\JavaSoft\Java Runtime Environment", @"SOFTWARE\Azul Systems\Zulu", @"SOFTWARE\BellSoft\Liberica" })
                using (var key = baseKey.OpenSubKey(root))
                {
                    if (key is null) continue;
                    foreach (var version in key.GetSubKeyNames())
                    using (var child = key.OpenSubKey(version))
                    {
                        var home = child?.GetValue("JavaHome") as string ?? child?.GetValue("InstallationPath") as string;
                        if (!string.IsNullOrWhiteSpace(home)) result.Add(Path.Combine(home, "bin", "java.exe"));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) { }
        }
        return (IReadOnlyList<string>)result;
    }, cancellationToken);
}

public sealed class PathEnvironmentScanner : IJavaScanner
{
    public Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(path => Path.Combine(path, "java.exe"))
            .Where(File.Exists)
            .ToArray();
        return Task.FromResult<IReadOnlyList<string>>(paths);
    }
}

public sealed class MicrosoftStoreJavaScanner : IJavaScanner
{
    public Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local", "runtime");
        if (!Directory.Exists(root)) return Task.FromResult<IReadOnlyList<string>>([]);
        var result = Directory.EnumerateFiles(root, "java.exe", SearchOption.AllDirectories).Take(128).ToArray();
        return Task.FromResult<IReadOnlyList<string>>(result);
    }
}

public sealed class WhereCommandScanner : IJavaScanner
{
    public async Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "where.exe",
                Arguments = "java",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null) return [];
            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(File.Exists).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException) { return []; }
    }
}

public sealed class DefaultPathsScanner : IJavaScanner
{
    public Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<string>>(() =>
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", "runtime"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            LauncherPaths.LauncherRoot,
            Path.Combine(LauncherPaths.LauncherRoot, "runtime")
        };
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            roots.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files"));
            roots.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files (x86)"));
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(drive.RootDirectory.FullName))
                    if (JavaConsts.MostPossibleKeywords.Any(keyword => Path.GetFileName(directory).Contains(keyword, StringComparison.OrdinalIgnoreCase))) roots.Add(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }

        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(Directory.Exists))
        {
            var queue = new Queue<(string Path, int Depth)>();
            queue.Enqueue((root, 0));
            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (current, depth) = queue.Dequeue();
                if (JavaConsts.ExcludeFolderNames.Any(name => current.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => string.Equals(part, name, StringComparison.OrdinalIgnoreCase)))) continue;
                var java = Path.Combine(current, "bin", "java.exe");
                if (File.Exists(java)) found.Add(java);
                if (depth >= 6) continue;
                try
                {
                    foreach (var child in Directory.EnumerateDirectories(current))
                    {
                        var name = Path.GetFileName(child);
                        if (JavaConsts.AllKeywords.Any(keyword => name.Contains(keyword, StringComparison.OrdinalIgnoreCase)) || LooksLikeVersion(name))
                            queue.Enqueue((child, depth + 1));
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
        return (IReadOnlyList<string>)found.ToArray();
    }, cancellationToken);

    private static bool LooksLikeVersion(string name) => name.Length <= 20 && name.Any(char.IsDigit)
        && name.All(character => char.IsDigit(character) || character is '.' or '_' or '-');
}
