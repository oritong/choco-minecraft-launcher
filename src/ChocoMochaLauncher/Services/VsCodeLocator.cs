using System.Diagnostics;
using System.IO;
using System.Security;
using ChocoMochaLauncher.Models;
using Microsoft.Win32;

namespace ChocoMochaLauncher.Services;

public interface IVsCodeLocator
{
    bool IsScanning { get; }
    bool IsCacheStale { get; }
    event EventHandler? Changed;
    VsCodeDetectionState GetSnapshot();
    Task<VsCodeDetectResult> DetectAsync(bool force = false, CancellationToken cancellationToken = default);
    Task<VsCodeDetectionState> SetManualPathAsync(string? path, CancellationToken cancellationToken = default);
    Task<bool> OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default);
}

public sealed class VsCodeLocator : IVsCodeLocator
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly string[] DriveContainerFolders =
    [
        "Program Files",
        "Program Files (x86)",
        "Programs",
        "Software",
        "Tools",
        "Apps",
        "Dev",
        "Editors",
        "Portable"
    ];

    private static readonly string[] StableFolderNames = ["Microsoft VS Code", "VSCode", "VS Code"];
    private static readonly string[] InsidersFolderNames = ["Microsoft VS Code Insiders", "VSCode Insiders", "VS Code Insiders"];

    private readonly SettingsStore _settings;
    private readonly Func<CancellationToken, Task<IReadOnlyList<(string Path, VsCodeDetectionSource Source)>>> _probe;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _snapshotLock = new();
    private VsCodeDetectionState _state = VsCodeDetectionState.Empty;
    private volatile bool _isScanning;

    public VsCodeLocator(SettingsStore settings)
        : this(settings, DefaultProbeAsync)
    {
    }

    public VsCodeLocator(
        SettingsStore settings,
        Func<CancellationToken, Task<IReadOnlyList<(string Path, VsCodeDetectionSource Source)>>> probe)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    public bool IsScanning => _isScanning;

    public bool IsCacheStale
    {
        get
        {
            var snapshot = GetSnapshot();
            return snapshot.LastCheckedUtc is null || DateTimeOffset.UtcNow - snapshot.LastCheckedUtc.Value >= CacheLifetime;
        }
    }

    public event EventHandler? Changed;

    public VsCodeDetectionState GetSnapshot()
    {
        lock (_snapshotLock)
        {
            return _state;
        }
    }

    public void ReloadManualFromSettings()
    {
        var manual = NormalizeOptionalPath(_settings.Tools.VsCodePath);
        VsCodeDetectionState next;
        lock (_snapshotLock)
        {
            next = BuildState(manual, _state.Candidates, _state.LastCheckedUtc);
            _state = next;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<VsCodeDetectResult> DetectAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (!force && !IsCacheStale)
        {
            var cached = GetSnapshot();
            var currentManual = NormalizeOptionalPath(_settings.Tools.VsCodePath);
            if (string.Equals(cached.ManualPath, currentManual, StringComparison.OrdinalIgnoreCase)
                && (cached.Active is null || cached.Active.IsStillAvailable))
            {
                return new VsCodeDetectResult(cached, ClearedInvalidManualPath: false);
            }
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!force && !IsCacheStale)
            {
                var cached = GetSnapshot();
                var currentManual = NormalizeOptionalPath(_settings.Tools.VsCodePath);
                if (string.Equals(cached.ManualPath, currentManual, StringComparison.OrdinalIgnoreCase)
                    && (cached.Active is null || cached.Active.IsStillAvailable))
                {
                    return new VsCodeDetectResult(cached, ClearedInvalidManualPath: false);
                }
            }

            _isScanning = true;
            var rawCandidates = await _probe(cancellationToken).ConfigureAwait(false);
            var candidates = DeduplicateAndRank(rawCandidates);
            var manualPath = NormalizeOptionalPath(_settings.Tools.VsCodePath);
            var clearedInvalidManual = false;

            if (force && !string.IsNullOrWhiteSpace(manualPath) && candidates.Count > 0)
            {
                var (manualInstall, _) = ValidateManualPath(manualPath);
                if (manualInstall is null)
                {
                    manualPath = null;
                    await _settings.SaveToolsAsync(new ToolSettings { VsCodePath = null }, cancellationToken).ConfigureAwait(false);
                    clearedInvalidManual = true;
                }
            }

            var checkedAt = DateTimeOffset.UtcNow;
            var next = BuildState(manualPath, candidates, checkedAt);
            lock (_snapshotLock)
            {
                _state = next;
            }
            Changed?.Invoke(this, EventArgs.Empty);
            return new VsCodeDetectResult(next, clearedInvalidManual);
        }
        finally
        {
            _isScanning = false;
            _gate.Release();
        }
    }

    public async Task<VsCodeDetectionState> SetManualPathAsync(string? path, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var normalized = NormalizeOptionalPath(path);
            if (normalized is not null)
            {
                var (resolved, reason) = ValidateManualPath(normalized);
                if (resolved is null)
                {
                    throw new InvalidOperationException(reason ?? "所选路径不是有效的 VS Code 可执行文件。");
                }
                normalized = resolved.ExecutablePath;
            }

            await _settings.SaveToolsAsync(new ToolSettings { VsCodePath = normalized }, cancellationToken).ConfigureAwait(false);

            IReadOnlyList<VsCodeInstallation> candidates;
            DateTimeOffset? checkedAt;
            lock (_snapshotLock)
            {
                candidates = _state.Candidates;
                checkedAt = _state.LastCheckedUtc;
            }

            var next = BuildState(normalized, candidates, checkedAt ?? DateTimeOffset.UtcNow);
            lock (_snapshotLock)
            {
                _state = next;
            }
            Changed?.Invoke(this, EventArgs.Empty);
            return next;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return Task.FromResult(false);
        }

        var active = GetSnapshot().Active;
        if (active is null || !active.IsStillAvailable)
        {
            return Task.FromResult(false);
        }

        try
        {
            if (active.IsCommandScript)
            {
                if (ContainsUnsafeCmdChars(active.ExecutablePath) || ContainsUnsafeCmdChars(folderPath))
                {
                    return Task.FromResult(false);
                }

                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/d /s /c \"\"{active.ExecutablePath}\" --reuse-window \"{folderPath}\"\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var process = Process.Start(startInfo);
                return Task.FromResult(process is not null);
            }
            else
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = active.ExecutablePath,
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add("--reuse-window");
                startInfo.ArgumentList.Add(folderPath);
                using var process = Process.Start(startInfo);
                return Task.FromResult(process is not null);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(false);
        }
    }

    internal static VsCodeDetectionState BuildState(
        string? manualPath,
        IReadOnlyList<VsCodeInstallation> candidates,
        DateTimeOffset? lastCheckedUtc)
    {
        var liveCandidates = candidates.Where(item => item.IsStillAvailable).ToArray();
        if (!string.IsNullOrWhiteSpace(manualPath))
        {
            var (manualInstall, invalidReason) = ValidateManualPath(manualPath);
            return manualInstall is not null
                ? new VsCodeDetectionState(manualInstall, liveCandidates, manualPath, null, lastCheckedUtc)
                : new VsCodeDetectionState(null, liveCandidates, manualPath, invalidReason, lastCheckedUtc);
        }

        return new VsCodeDetectionState(liveCandidates.FirstOrDefault(), liveCandidates, null, null, lastCheckedUtc);
    }

    public static (VsCodeInstallation? Installation, string? InvalidReason) ValidateManualPath(string path)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, "路径格式无效。");
        }

        if (Directory.Exists(fullPath))
        {
            var inDir = ResolveFromDirectory(fullPath);
            if (inDir is null)
            {
                return (null, $"目录中未找到 Code.exe：{fullPath}");
            }
            fullPath = inDir;
        }

        if (!File.Exists(fullPath))
        {
            return (null, $"文件不存在：{fullPath}");
        }

        var resolved = ResolveFromCandidatePath(fullPath, allowArbitraryExe: true);
        if (resolved is null)
        {
            var extension = Path.GetExtension(fullPath);
            if (!string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase))
            {
                return (null, "请选择有效的可执行文件（Code.exe 或 code.cmd）。");
            }
            return (null, "文件不是有效的 Windows 可执行程序。");
        }

        return (CreateInstallation(resolved.Value.Path, VsCodeDetectionSource.Manual, resolved.Value.IsCommandScript), null);
    }

    public static IReadOnlyList<VsCodeInstallation> DeduplicateAndRank(
        IEnumerable<(string Path, VsCodeDetectionSource Source)> rawCandidates)
    {
        var seen = new Dictionary<string, VsCodeInstallation>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rawPath, source) in rawCandidates)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) continue;
            var resolved = ResolveFromCandidatePath(rawPath, allowArbitraryExe: false);
            if (resolved is null) continue;

            var installation = CreateInstallation(resolved.Value.Path, source, resolved.Value.IsCommandScript);
            if (seen.TryGetValue(installation.ExecutablePath, out var existing))
            {
                if (installation.Source < existing.Source)
                {
                    seen[installation.ExecutablePath] = installation;
                }
                continue;
            }

            seen[installation.ExecutablePath] = installation;
        }

        return seen.Values
            .OrderBy(item => item.IsInsiders)
            .ThenBy(item => item.IsCommandScript)
            .ThenBy(item => item.Source)
            .ThenBy(item => item.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static (string Path, bool IsCommandScript)? ResolveFromCandidatePath(string candidatePath, bool allowArbitraryExe)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(candidatePath.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (Directory.Exists(fullPath))
        {
            var dirExe = ResolveFromDirectory(fullPath);
            return dirExe is not null && IsValidPeHeader(dirExe) ? (dirExe, false) : null;
        }

        if (!File.Exists(fullPath))
        {
            return null;
        }

        var fileName = Path.GetFileName(fullPath);
        var folder = Path.GetDirectoryName(fullPath) ?? string.Empty;
        var parentFolder = Directory.GetParent(folder)?.FullName;

        // If PATH / where.exe points to bin\code or bin\code.cmd (or Insiders), prefer sibling/parent GUI executable.
        if (string.Equals(fileName, "code", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "code.cmd", StringComparison.OrdinalIgnoreCase))
        {
            var preferred = FirstValidExe(
                Path.Combine(folder, "Code.exe"),
                parentFolder is null ? null : Path.Combine(parentFolder, "Code.exe"));
            if (preferred is not null) return (preferred, false);
            var cmdPath = string.Equals(fileName, "code.cmd", StringComparison.OrdinalIgnoreCase)
                ? fullPath
                : Path.Combine(folder, "code.cmd");
            return File.Exists(cmdPath) ? (Path.GetFullPath(cmdPath), true) : null;
        }

        if (string.Equals(fileName, "code-insiders", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "code-insiders.cmd", StringComparison.OrdinalIgnoreCase))
        {
            var preferred = FirstValidExe(
                Path.Combine(folder, "Code - Insiders.exe"),
                parentFolder is null ? null : Path.Combine(parentFolder, "Code - Insiders.exe"));
            if (preferred is not null) return (preferred, false);
            var cmdPath = string.Equals(fileName, "code-insiders.cmd", StringComparison.OrdinalIgnoreCase)
                ? fullPath
                : Path.Combine(folder, "code-insiders.cmd");
            return File.Exists(cmdPath) ? (Path.GetFullPath(cmdPath), true) : null;
        }

        if (string.Equals(fileName, "Code.exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "Code - Insiders.exe", StringComparison.OrdinalIgnoreCase))
        {
            return IsValidPeHeader(fullPath) ? (fullPath, false) : null;
        }

        if (allowArbitraryExe)
        {
            var extension = Path.GetExtension(fullPath);
            if (string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase))
            {
                return IsValidPeHeader(fullPath) ? (fullPath, false) : null;
            }
            if (string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase))
            {
                return (fullPath, true);
            }
        }

        return null;
    }

    public static string? CleanDisplayIconPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var text = raw.Trim();
        if (text.StartsWith('"'))
        {
            var closeQuote = text.IndexOf('"', 1);
            if (closeQuote > 1) return text[1..closeQuote].Trim();
        }
        var commaIndex = text.LastIndexOf(',');
        if (commaIndex > 0 && int.TryParse(text[(commaIndex + 1)..].Trim(), out _))
        {
            text = text[..commaIndex];
        }
        return text.Trim().Trim('"');
    }

    public static string? ExtractCommandExecutable(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return null;
        var text = commandLine.Trim();
        if (text.StartsWith('"'))
        {
            var closeQuote = text.IndexOf('"', 1);
            return closeQuote > 1 ? text[1..closeQuote].Trim() : null;
        }

        var exeIndex = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex >= 0)
        {
            return text[..(exeIndex + 4)].Trim();
        }

        var firstSpace = text.IndexOf(' ');
        return firstSpace > 0 ? text[..firstSpace].Trim() : text;
    }

    internal static bool IsValidPeHeader(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length < 64) return false;
            Span<byte> header = stackalloc byte[2];
            return stream.Read(header) == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? ResolveFromDirectory(string directory) => FirstValidExe(
        Path.Combine(directory, "Code.exe"),
        Path.Combine(directory, "Code - Insiders.exe"));

    private static string? FirstValidExe(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                var full = Path.GetFullPath(candidate);
                if (File.Exists(full) && IsValidPeHeader(full)) return full;
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }
        return null;
    }

    private static VsCodeInstallation CreateInstallation(string fullPath, VsCodeDetectionSource source, bool isCommandScript)
    {
        var fileName = Path.GetFileName(fullPath);
        var isInsiders = fileName.Contains("insiders", StringComparison.OrdinalIgnoreCase)
            || fullPath.Contains("VS Code Insiders", StringComparison.OrdinalIgnoreCase);
        var version = isCommandScript ? null : ReadFileVersion(fullPath);
        return new VsCodeInstallation(fullPath, source, version, isInsiders, isCommandScript);
    }

    private static string? ReadFileVersion(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            var raw = !string.IsNullOrWhiteSpace(info.ProductVersion) ? info.ProductVersion : info.FileVersion;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var plus = raw.IndexOf('+');
            if (plus > 0) raw = raw[..plus];
            return raw.Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FileNotFoundException)
        {
            return null;
        }
    }

    private static async Task<IReadOnlyList<(string Path, VsCodeDetectionSource Source)>> DefaultProbeAsync(CancellationToken cancellationToken)
    {
        var collected = new List<(string Path, VsCodeDetectionSource Source)>();

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            CollectFromRegistryAppPaths(collected);
            CollectFromRegistryUninstall(collected);
            CollectFromRegistryProtocol(collected);
            CollectFromDefaultDirectories(collected);
            CollectFromPathEnvironment(collected);
            CollectFromWindowsApps(collected);
            CollectFromFixedDrives(collected, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);

        foreach (var command in new[] { "code", "code-insiders" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var path in await RunWhereAsync(command, cancellationToken).ConfigureAwait(false))
            {
                collected.Add((path, VsCodeDetectionSource.WhereCommand));
            }
        }

        return collected;
    }

    private static void CollectFromRegistryAppPaths(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                foreach (var subPath in new[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Code.exe",
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Code - Insiders.exe"
                })
                using (var key = baseKey.OpenSubKey(subPath))
                {
                    var value = key?.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        target.Add((value.Trim().Trim('"'), VsCodeDetectionSource.RegistryAppPaths));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) { }
        }
    }

    private static void CollectFromRegistryUninstall(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    try
                    {
                        using var app = uninstall.OpenSubKey(name);
                        var displayName = app?.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(displayName)
                            || !displayName.Contains("Visual Studio Code", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var installLocation = app?.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(installLocation))
                        {
                            target.Add((Path.Combine(installLocation.Trim().Trim('"'), "Code.exe"), VsCodeDetectionSource.RegistryUninstall));
                            target.Add((Path.Combine(installLocation.Trim().Trim('"'), "Code - Insiders.exe"), VsCodeDetectionSource.RegistryUninstall));
                        }

                        var displayIcon = CleanDisplayIconPath(app?.GetValue("DisplayIcon") as string);
                        if (!string.IsNullOrWhiteSpace(displayIcon))
                        {
                            target.Add((displayIcon, VsCodeDetectionSource.RegistryUninstall));
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) { }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) { }
        }
    }

    private static void CollectFromRegistryProtocol(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        var keyPaths = new[]
        {
            @"SOFTWARE\Classes\vscode\shell\open\command",
            @"SOFTWARE\Classes\vscode-insiders\shell\open\command",
            @"SOFTWARE\Classes\Applications\Code.exe\shell\open\command",
            @"SOFTWARE\Classes\Applications\Code - Insiders.exe\shell\open\command"
        };

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                foreach (var keyPath in keyPaths)
                using (var key = baseKey.OpenSubKey(keyPath))
                {
                    var exe = ExtractCommandExecutable(key?.GetValue(null) as string);
                    if (!string.IsNullOrWhiteSpace(exe))
                    {
                        target.Add((exe, VsCodeDetectionSource.RegistryProtocol));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException) { }
        }
    }

    private static void CollectFromDefaultDirectories(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        // External program install locations (not CML config directories).
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var defaults = new[]
        {
            Path.Combine(localAppData, "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(programFiles, "Microsoft VS Code", "Code.exe"),
            Path.Combine(programFilesX86, "Microsoft VS Code", "Code.exe"),
            Path.Combine(userProfile, "scoop", "apps", "vscode", "current", "Code.exe"),
            Path.Combine(localAppData, "Programs", "Microsoft VS Code Insiders", "Code - Insiders.exe"),
            Path.Combine(programFiles, "Microsoft VS Code Insiders", "Code - Insiders.exe"),
            Path.Combine(programFilesX86, "Microsoft VS Code Insiders", "Code - Insiders.exe"),
            Path.Combine(userProfile, "scoop", "apps", "vscode-insiders", "current", "Code - Insiders.exe")
        };

        foreach (var path in defaults)
        {
            if (File.Exists(path)) target.Add((path, VsCodeDetectionSource.DefaultDirectory));
        }
    }

    private static void CollectFromPathEnvironment(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var rawFolder in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var folder = rawFolder.Trim('"');
            if (string.IsNullOrWhiteSpace(folder)) continue;
            try
            {
                foreach (var file in new[] { "Code.exe", "code.cmd", "code", "Code - Insiders.exe", "code-insiders.cmd", "code-insiders" })
                {
                    var candidate = Path.Combine(folder, file);
                    if (File.Exists(candidate)) target.Add((candidate, VsCodeDetectionSource.PathEnvironment));
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
    }

    private static void CollectFromWindowsApps(List<(string Path, VsCodeDetectionSource Source)> target)
    {
        // External WindowsApps alias location (not a CML config directory).
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var alias = Path.Combine(localAppData, "Microsoft", "WindowsApps", "code.exe");
        if (File.Exists(alias)) target.Add((alias, VsCodeDetectionSource.WindowsApps));
    }

    private static void CollectFromFixedDrives(List<(string Path, VsCodeDetectionSource Source)> target, CancellationToken cancellationToken)
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = drive.RootDirectory.FullName;
            CheckDirectInstallFolders(root, target);
            foreach (var container in DriveContainerFolders)
            {
                var containerPath = Path.Combine(root, container);
                if (Directory.Exists(containerPath))
                {
                    CheckDirectInstallFolders(containerPath, target);
                }
            }

            try
            {
                foreach (var child in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(child);
                    if (!LooksLikeVsCodeFolder(name)) continue;
                    var stable = Path.Combine(child, "Code.exe");
                    if (File.Exists(stable)) target.Add((stable, VsCodeDetectionSource.FixedDriveScan));
                    var insiders = Path.Combine(child, "Code - Insiders.exe");
                    if (File.Exists(insiders)) target.Add((insiders, VsCodeDetectionSource.FixedDriveScan));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void CheckDirectInstallFolders(string parentFolder, List<(string Path, VsCodeDetectionSource Source)> target)
    {
        foreach (var folder in StableFolderNames)
        {
            var candidate = Path.Combine(parentFolder, folder, "Code.exe");
            if (File.Exists(candidate)) target.Add((candidate, VsCodeDetectionSource.FixedDriveScan));
        }
        foreach (var folder in InsidersFolderNames)
        {
            var candidate = Path.Combine(parentFolder, folder, "Code - Insiders.exe");
            if (File.Exists(candidate)) target.Add((candidate, VsCodeDetectionSource.FixedDriveScan));
        }
    }

    private static bool LooksLikeVsCodeFolder(string name) =>
        name.Contains("vs code", StringComparison.OrdinalIgnoreCase)
        || name.Contains("vscode", StringComparison.OrdinalIgnoreCase)
        || name.Contains("visual studio code", StringComparison.OrdinalIgnoreCase);

    private static async Task<IReadOnlyList<string>> RunWhereAsync(string command, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "where.exe",
                Arguments = command,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null) return [];
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return output
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(File.Exists)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        {
            return [];
        }
    }

    private static string? NormalizeOptionalPath(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('"');

    private static bool ContainsUnsafeCmdChars(string value) =>
        value.IndexOfAny(['"', '\r', '\n', '\0']) >= 0;
}
