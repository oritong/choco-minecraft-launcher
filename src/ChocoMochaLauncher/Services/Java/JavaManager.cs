using ChocoMochaLauncher.Models;
using System.IO;

namespace ChocoMochaLauncher.Services.Java;

public sealed class JavaManager
{
    private readonly SettingsStore _settings;
    private readonly IJavaParser _parser;
    private readonly IReadOnlyList<IJavaScanner> _scanners;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _lastScan;
    private List<JavaEntry> _entries = [];
    public bool IsScanning { get; private set; }

    public JavaManager(SettingsStore settings, IJavaParser? parser = null, IEnumerable<IJavaScanner>? scanners = null)
    {
        _settings = settings;
        _parser = parser ?? new PeHeaderParser();
        _scanners = (scanners ?? [new RegistryJavaScanner(), new DefaultPathsScanner(), new PathEnvironmentScanner(), new MicrosoftStoreJavaScanner(), new WhereCommandScanner()]).ToArray();
        LoadFromSettings();
    }

    public IReadOnlyList<JavaEntry> Entries => _entries;
    public string? SelectedPath => _settings.Java.SelectedPath;

    public void ReloadFromSettings()
    {
        _entries = [];
        LoadFromSettings();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task<JavaScanResult> ScanJavaAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (!force && DateTimeOffset.UtcNow - _lastScan < TimeSpan.FromSeconds(13)) return new(_entries.Count, 0, _entries);
        if (!await _gate.WaitAsync(TimeSpan.FromSeconds(7), cancellationToken)) return new(_entries.Count, 0, _entries);
        try
        {
            IsScanning = true;
            _lastScan = DateTimeOffset.UtcNow;
            var scans = await Task.WhenAll(_scanners.Select(async scanner =>
            {
                try { return await scanner.ScanAsync(cancellationToken); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    System.Diagnostics.Trace.WriteLine($"[Java] Scanner {scanner.GetType().Name} failed: {exception.Message}");
                    return (IReadOnlyList<string>)[];
                }
            }));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scan in scans)
                foreach (var path in scan)
                    if (TryNormalize(path) is { } normalized && !IsExcluded(normalized)) paths.Add(normalized);
            var parsed = await Task.WhenAll(paths.Select(path => Task.Run(() => _parser.Parse(path), cancellationToken)));
            var before = _entries.Count;
            var updated = _entries.ToList();
            foreach (var installation in parsed.Where(installation => installation is not null).Cast<JavaInstallation>())
            {
                if (updated.Any(entry => string.Equals(entry.Installation.JavaExePath, installation.JavaExePath, StringComparison.OrdinalIgnoreCase))) continue;
                updated.Add(new JavaEntry { Installation = installation, Source = JavaSource.AutoScanned, IsEnabled = ShouldEnableByDefault(installation) });
            }
            _entries = updated;
            Sort();
            await SaveAsync(cancellationToken);
            return new(_entries.Count, _entries.Count - before, _entries);
        }
        finally { IsScanning = false; _gate.Release(); }
    }

    public async Task<JavaEntry?> AddManualAsync(string javaExePath, CancellationToken cancellationToken = default)
        => await AddOrGetAsync(javaExePath, JavaSource.ManualAdded, cancellationToken);

    public async Task<JavaEntry?> AddOrGetAsync(string javaExePath, JavaSource source = JavaSource.AutoScanned, CancellationToken cancellationToken = default)
    {
        var normalized = TryNormalize(javaExePath);
        if (normalized is null) return null;
        var existing = _entries.FirstOrDefault(entry => string.Equals(entry.Installation.JavaExePath, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        var installation = _parser.Parse(normalized);
        if (installation is null) return null;
        var entry = new JavaEntry { Installation = installation, Source = source, IsEnabled = ShouldEnableByDefault(installation) };
        _entries.Add(entry);
        Sort();
        await SaveAsync(cancellationToken);
        return entry;
    }

    public async Task SetEnabledAsync(JavaEntry entry, bool enabled, CancellationToken cancellationToken = default)
    {
        if (!enabled && string.Equals(_settings.Java.SelectedPath, entry.Installation.JavaExePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("请先取消选择此 Java 作为默认 Java 后再禁用。");
        entry.IsEnabled = enabled;
        await SaveAsync(cancellationToken);
    }

    public async Task SetSelectedAsync(string? path, CancellationToken cancellationToken = default)
    {
        if (path is not null && !_entries.Any(entry => entry.IsEnabled && entry.Installation.IsStillAvailable
            && string.Equals(entry.Installation.JavaExePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("只能选择列表中可用且已启用的 Java。");
        _settings.Java.SelectedPath = path;
        await _settings.SaveJavaAsync(_settings.Java, cancellationToken);
    }

    public async Task RemoveAsync(JavaEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry.Source is not JavaSource.ManualAdded and not JavaSource.AutoInstalled
            && entry.Installation.IsStillAvailable)
            throw new InvalidOperationException("只能移除手动添加或启动器安装的 Java。");
        _entries.Remove(entry);
        if (string.Equals(_settings.Java.SelectedPath, entry.Installation.JavaExePath, StringComparison.OrdinalIgnoreCase)) _settings.Java.SelectedPath = null;
        await SaveAsync(cancellationToken);
    }

    private void LoadFromSettings()
    {
        foreach (var saved in _settings.Java.Entries ?? [])
        {
            var installation = _parser.Parse(saved.Path);
            if (installation is null)
            {
                try
                {
                    var fullPath = Path.GetFullPath(saved.Path);
                    if (!string.Equals(Path.GetFileName(fullPath), "java.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    installation = new JavaInstallation(Path.GetDirectoryName(fullPath)!, new Version(0, 0), JavaBrand.Unknown, MachineArchitecture.Unknown, false, false);
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { continue; }
            }
            _entries.Add(new JavaEntry { Installation = installation, IsEnabled = saved.Enabled, Source = saved.Source });
        }
        Sort();
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        _settings.Java.Entries = _entries.Select(entry => new JavaEntrySettings { Path = entry.Installation.JavaExePath, Enabled = entry.IsEnabled, Source = entry.Source }).ToList();
        _settings.Java.ListVersion = 1;
        await _settings.SaveJavaAsync(_settings.Java, cancellationToken);
    }

    private void Sort() => _entries = _entries.OrderByDescending(entry => entry.IsEnabled).ThenByDescending(entry => entry.Installation.MajorVersion).ThenBy(entry => entry.Installation.IsJre).ThenBy(entry => entry.Installation.JavaFolder, StringComparer.OrdinalIgnoreCase).ToList();

    private static string? TryNormalize(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            return File.Exists(full) && string.Equals(Path.GetFileName(full), "java.exe", StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException) { return null; }
    }

    private static bool IsExcluded(string path) => path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        .Any(segment => JavaConsts.ExcludeFolderNames.Contains(segment, StringComparer.OrdinalIgnoreCase));

    public static bool ShouldEnableByDefault(JavaInstallation installation)
    {
        if (installation.IsJre && installation.MajorVersion > 8) return false;
        if (installation.Is64Bit != Environment.Is64BitOperatingSystem) return false;
        var lib = Path.Combine(Directory.GetParent(installation.JavaFolder)?.FullName ?? installation.JavaFolder, "lib");
        return installation.IsJre ? File.Exists(Path.Combine(lib, "rt.jar")) : File.Exists(Path.Combine(lib, "jvm.lib"));
    }
}
