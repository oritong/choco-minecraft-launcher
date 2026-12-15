using ChocoMochaLauncher.Models;
using System.IO;
using System.Diagnostics;

namespace ChocoMochaLauncher.Services.Java;

public sealed class JavaSelector
{
    private readonly JavaManager _manager;
    public JavaSelector(JavaManager manager) => _manager = manager;

    public JavaSelectionResult? Select(Version? minVersion, Version? maxVersion, IReadOnlySet<int>? compatibleMajors,
        InstanceSettings? instance, bool enforceVersionRange)
    {
        var entries = _manager.Entries;
        if (instance?.JavaPreference is JavaPreferenceExist exist)
        {
            var selected = entries.FirstOrDefault(entry => string.Equals(Path.GetFullPath(entry.Installation.JavaExePath), Path.GetFullPath(exist.Path), StringComparison.OrdinalIgnoreCase));
            if (selected is { IsEnabled: true } && selected.Installation.IsStillAvailable && (enforceVersionRange ? IsCompatible(selected, minVersion, maxVersion, compatibleMajors) : true))
            {
                Trace.WriteLine($"[Java] Selected instance Java {selected.Installation.JavaExePath}.");
                return new(selected);
            }
        }
        else if (instance?.JavaPreference is JavaPreferenceRelative relative)
        {
            var path = Path.GetFullPath(Path.Combine(LauncherPaths.LauncherRoot, relative.RelativePath));
            if (path.StartsWith(LauncherPaths.LauncherRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var selected = entries.FirstOrDefault(entry => string.Equals(entry.Installation.JavaExePath, path, StringComparison.OrdinalIgnoreCase));
                if (selected is { IsEnabled: true } && selected.Installation.IsStillAvailable && (enforceVersionRange ? IsCompatible(selected, minVersion, maxVersion, compatibleMajors) : true))
                {
                    Trace.WriteLine($"[Java] Selected relative Java {selected.Installation.JavaExePath}.");
                    return new(selected);
                }
            }
        }
        if (!string.IsNullOrWhiteSpace(_manager.SelectedPath))
        {
            var selected = entries.FirstOrDefault(entry => string.Equals(entry.Installation.JavaExePath, _manager.SelectedPath, StringComparison.OrdinalIgnoreCase));
            if (selected is { IsEnabled: true } && selected.Installation.IsStillAvailable
                && (!enforceVersionRange || IsCompatible(selected, minVersion, maxVersion, compatibleMajors)))
            {
                Trace.WriteLine($"[Java] Selected global Java {selected.Installation.JavaExePath}.");
                return new(selected);
            }
        }
        return SelectAutomatic(minVersion, maxVersion, compatibleMajors);
    }

    public JavaSelectionResult? SelectAutomatic(Version? minVersion = null, Version? maxVersion = null,
        IReadOnlySet<int>? compatibleMajors = null)
    {
        var candidate = _manager.Entries.Where(entry => entry.IsEnabled && entry.Installation.IsStillAvailable
                && IsCompatible(entry, minVersion, maxVersion, compatibleMajors))
            .OrderBy(entry => entry.Installation.MajorVersion)
            .ThenBy(entry => entry.Installation.IsJre)
            .ThenBy(entry => entry.Installation.Brand)
            .ThenByDescending(entry => entry.Installation.Version)
            .FirstOrDefault();
        Trace.WriteLine(candidate is null ? "[Java] No compatible enabled Java entry was found." : $"[Java] Automatically selected {candidate.Installation.JavaExePath}.");
        return candidate is null ? null : new(candidate);
    }

    public async Task<JavaSelectionResult?> SelectAsync(Version? minVersion, Version? maxVersion,
        IReadOnlySet<int>? compatibleMajors, InstanceSettings? instance, bool enforceVersionRange,
        CancellationToken cancellationToken = default)
    {
        if (instance?.JavaPreference is JavaPreferenceExist exist)
            await _manager.AddOrGetAsync(exist.Path, cancellationToken: cancellationToken);
        else if (instance?.JavaPreference is JavaPreferenceRelative relative)
        {
            try
            {
                var path = Path.GetFullPath(Path.Combine(LauncherPaths.LauncherRoot, relative.RelativePath));
                if (path.StartsWith(LauncherPaths.LauncherRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    await _manager.AddOrGetAsync(path, cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        if (!string.IsNullOrWhiteSpace(_manager.SelectedPath))
            await _manager.AddOrGetAsync(_manager.SelectedPath, cancellationToken: cancellationToken);
        if (Select(minVersion, maxVersion, compatibleMajors, instance, enforceVersionRange) is { } selected) return selected;
        await _manager.ScanJavaAsync(cancellationToken: cancellationToken);
        return Select(minVersion, maxVersion, compatibleMajors, instance, enforceVersionRange);
    }

    private static bool IsCompatible(JavaEntry entry, Version? min, Version? max, IReadOnlySet<int>? majors)
    {
        var version = entry.Installation.Version;
        return (min is null || version >= min) && (max is null || version <= max) && (majors is null || majors.Contains(entry.Installation.MajorVersion));
    }
}
