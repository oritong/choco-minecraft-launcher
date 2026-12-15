using System.IO;
using Microsoft.VisualBasic.FileIO;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class InstanceCatalog
{
    public const string DefaultGameFolderDisplayName = "默认目录";
    public static string DefaultGameFolderPath => LauncherPaths.DefaultGameFolderPath;
    private readonly JsonInstanceLibraryStore _store;
    private readonly InstanceScanner _scanner;
    private readonly SettingsStore? _settings;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, IReadOnlyList<MinecraftInstance>> _scanned = [];
    private InstanceLibrary? _library;

    public InstanceCatalog(JsonInstanceLibraryStore store, InstanceScanner scanner, SettingsStore? settings = null)
    {
        _store = store;
        _scanner = scanner;
        _settings = settings;
    }

    public InstanceLibrary Library => _library ?? throw new InvalidOperationException("实例库尚未加载。");

    public bool IsJavaSelectedByAnyInstance(string javaExePath)
    {
        if (_library is null) return false;
        string normalized;
        try { normalized = Path.GetFullPath(javaExePath); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        return _library.Instances.Values.Any(item => item.Settings.JavaPreference switch
        {
            JavaPreferenceExist exist => PathsEqual(exist.Path, normalized),
            JavaPreferenceRelative relative => PathsEqual(Path.Combine(LauncherPaths.LauncherRoot, relative.RelativePath), normalized),
            _ => false
        });
    }

    private static bool PathsEqual(string first, string second)
    {
        try { return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    public IReadOnlyList<GameFolder> GetGameFolders() =>
        (_library?.Folders ?? [])
            .OrderBy(folder => IsDefaultGameFolderPath(folder.Path) ? 0 : 1)
            .ThenBy(folder => folder.SortOrder)
            .ToArray();

    public GameFolder? GetGameFolder(Guid folderId) =>
        _library?.Folders.FirstOrDefault(folder => folder.Id == folderId);

    public static bool IsDefaultGameFolderPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            return string.Equals(JsonInstanceLibraryStore.NormalizePath(path),
                JsonInstanceLibraryStore.NormalizePath(LauncherPaths.DefaultGameFolderPath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public async Task<GameFolder> EnsureGameFolderAsync(string path, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeCandidate(path) ?? throw new ArgumentException("游戏文件夹路径无效。", nameof(path));
        await LoadAsync(cancellationToken);
        var existing = Library.Folders.FirstOrDefault(folder => string.Equals(folder.Path, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        await AddFoldersAsync([normalized], cancellationToken);
        return Library.Folders.First(folder => string.Equals(folder.Path, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<GameFolder> EnsureDefaultGameFolderAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(DefaultGameFolderPath);
            Directory.CreateDirectory(LauncherPaths.VersionsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException($"无法创建默认目录：{DefaultGameFolderPath}", exception);
        }
        await LoadAsync(cancellationToken);
        var existing = Library.Folders.FirstOrDefault(folder =>
            IsDefaultGameFolderPath(folder.Path));
        if (existing is not null)
        {
            if (!string.Equals(existing.DisplayName, DefaultGameFolderDisplayName, StringComparison.Ordinal))
            {
                existing.DisplayName = DefaultGameFolderDisplayName;
                await _store.SaveAsync(Library, cancellationToken);
                await RefreshAsync(cancellationToken);
            }
            return Library.Folders.First(folder => folder.Id == existing.Id);
        }

        await AddFoldersAsync([DefaultGameFolderPath], cancellationToken);
        var folder = Library.Folders.First(item => IsDefaultGameFolderPath(item.Path));
        if (!string.Equals(folder.DisplayName, DefaultGameFolderDisplayName, StringComparison.Ordinal))
        {
            folder.DisplayName = DefaultGameFolderDisplayName;
            await _store.SaveAsync(Library, cancellationToken);
            await RefreshAsync(cancellationToken);
        }
        return Library.Folders.First(item => item.Id == folder.Id);
    }

    public async Task<IReadOnlyList<MinecraftInstance>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            await ScanFoldersCoreAsync(cancellationToken);
            await EnsureCurrentInstanceCoreAsync(AllInstancesCore(), cancellationToken);
            return AllInstancesCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<MinecraftInstance>> RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            await ScanFoldersCoreAsync(cancellationToken);
            await EnsureCurrentInstanceCoreAsync(AllInstancesCore(), cancellationToken);
            return AllInstancesCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<int> AddFoldersAsync(IEnumerable<string> paths, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            var existing = new HashSet<string>(_library.Folders.Select(folder => folder.Path), StringComparer.OrdinalIgnoreCase);
            var added = 0;
            foreach (var raw in paths)
            {
                var normalized = NormalizeCandidate(raw);
                if (normalized is null || !existing.Add(normalized)) continue;
                var name = JsonInstanceLibraryStore.DefaultFolderName(normalized);
                if (_library.Folders.Any(folder => string.Equals(folder.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
                {
                    name = MakeUniqueName(name);
                }

                _library.Folders.Add(new GameFolder
                {
                    Path = normalized,
                    DisplayName = name,
                    SortOrder = _library.Folders.Count
                });
                added++;
            }

            if (added > 0)
            {
                await _store.SaveAsync(_library, cancellationToken);
                await ScanFoldersCoreAsync(cancellationToken);
            }

            return added;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveFolderAsync(Guid folderId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            var removed = _library.Folders.FirstOrDefault(folder => folder.Id == folderId);
            if (removed is null) return;
            if (IsDefaultGameFolderPath(removed.Path))
                throw new InvalidOperationException("默认目录是启动器的固定来源，不能重命名或移出实例库。");
            _library.Folders.Remove(removed);
            var prefix = folderId.ToString("N") + "/";
            foreach (var key in _library.Instances.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                _library.Instances.Remove(key);
            }

            if (!string.IsNullOrWhiteSpace(_library.CurrentInstanceKey)
                && _library.CurrentInstanceKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                _library.CurrentInstanceKey = null;
            }

            _scanned.Remove(folderId);
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RenameFolderAsync(Guid folderId, string displayName, CancellationToken cancellationToken = default)
    {
        var normalized = displayName.Trim();
        if (normalized.Length is < 1 or > 40) throw new ArgumentException("文件夹名称需要在 1 到 40 个字符之间。", nameof(displayName));
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            if (_library.Folders.Any(folder => folder.Id != folderId && string.Equals(folder.DisplayName, normalized, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("已有同名文件夹，请换一个名称。");
            var folder = _library.Folders.FirstOrDefault(folder => folder.Id == folderId) ?? throw new InvalidOperationException("找不到文件夹。");
            if (IsDefaultGameFolderPath(folder.Path))
                throw new InvalidOperationException("默认目录是启动器的固定来源，不能重命名或移出实例库。");
            folder.DisplayName = normalized;
            await _store.SaveAsync(_library, cancellationToken);
            await ScanFoldersCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetFavoriteAsync(MinecraftInstance instance, bool isFavorite, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            GetOverride(instance).IsFavorite = isFavorite;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RenameInstanceAsync(MinecraftInstance instance, string displayName, CancellationToken cancellationToken = default)
    {
        var normalized = displayName.Trim();
        if (normalized.Length is < 1 or > 40) throw new ArgumentException("实例名称需要在 1 到 40 个字符之间。", nameof(displayName));
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            GetOverride(instance).DisplayName = normalized;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public string GetDisplayName(MinecraftInstance instance)
    {
        if (_library is null) return instance.DisplayName;
        return _library.Instances.TryGetValue(instance.Key, out var value) && value is not null && !string.IsNullOrWhiteSpace(value.DisplayName)
            ? value.DisplayName!
            : instance.DisplayName;
    }

    public bool IsFavorite(MinecraftInstance instance) =>
        _library is not null && _library.Instances.TryGetValue(instance.Key, out var value) && value is not null && value.IsFavorite;

    public string? GetDescription(MinecraftInstance instance) =>
        _library is not null && _library.Instances.TryGetValue(instance.Key, out var value) && value is not null
            ? value.Description
            : null;

    public string GetIcon(MinecraftInstance instance)
    {
        if (_library?.Instances.TryGetValue(instance.Key, out var value) == true
            && value is not null && value.Icon is { Kind: "loader", Value: { Length: > 0 } icon })
            return NormalizeIcon(icon);
        return InferIcon(instance);
    }

    public async Task SetIconAsync(MinecraftInstance instance, string icon, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeIcon(icon);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            GetOverride(instance).Icon = new InstanceIcon { Kind = "loader", Value = normalized };
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public DateTimeOffset? GetLastLaunchedAt(MinecraftInstance instance) =>
        _library is not null && _library.Instances.TryGetValue(instance.Key, out var value) && value is not null
            ? value.LastLaunchedAt
            : null;

    public async Task RecordLastLaunchedAsync(MinecraftInstance instance, DateTimeOffset? launchedAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            GetOverride(instance).LastLaunchedAt = launchedAt ?? DateTimeOffset.Now;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public string? GetCurrentInstanceKey() => _library?.CurrentInstanceKey;

    public MinecraftInstance? ResolveCurrentInstance(IReadOnlyList<MinecraftInstance> instances)
    {
        ArgumentNullException.ThrowIfNull(instances);
        return ResolveCurrentInstanceCore(instances);
    }

    public async Task SetCurrentInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            _library.CurrentInstanceKey = instance.Key;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance?> EnsureCurrentInstanceAsync(IReadOnlyList<MinecraftInstance> instances, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instances);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            return await EnsureCurrentInstanceCoreAsync(instances, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public string? ResolveInstanceFolder(MinecraftInstance instance, InstanceFolderKind kind)
    {
        if (instance.IsBroken || !Directory.Exists(instance.Path)) return null;
        var instanceRoot = NormalizeExistingDirectory(instance.Path);
        if (instanceRoot is null) return null;
        if (kind == InstanceFolderKind.InstanceRoot) return instanceRoot;

        var settings = GetSettings(instance);
        var globalIsolation = _settings?.Launcher.DefaultVersionIsolation == InheritChoice.Off
            ? InheritChoice.Off
            : InheritChoice.On;
        var isolation = settings.VersionIsolation == InheritChoice.Inherit
            ? globalIsolation
            : settings.VersionIsolation;
        var basePath = instanceRoot;
        if (isolation == InheritChoice.Off)
        {
            var source = _library?.Folders.FirstOrDefault(folder => folder.Id == instance.FolderId);
            basePath = source is null ? null : NormalizeExistingDirectory(source.Path);
            if (basePath is null) return null;
        }

        var relative = kind switch
        {
            InstanceFolderKind.Saves => "saves",
            InstanceFolderKind.Mods => "mods",
            InstanceFolderKind.ResourcePacks => "resourcepacks",
            InstanceFolderKind.ShaderPacks => "shaderpacks",
            InstanceFolderKind.Config => "config",
            InstanceFolderKind.Logs => "logs",
            InstanceFolderKind.Schematics => "schematics",
            InstanceFolderKind.Screenshots => "screenshots",
            _ => null
        };
        if (relative is null) return null;
        var candidate = Path.GetFullPath(Path.Combine(basePath, relative));
        return IsWithin(candidate, basePath) ? candidate : null;
    }

    public async Task DeleteInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            var path = JsonInstanceLibraryStore.NormalizePath(instance.Path);
            if (Directory.Exists(path))
            {
                FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }

            _library.Instances.Remove(instance.Key);
            if (string.Equals(_library.CurrentInstanceKey, instance.Key, StringComparison.OrdinalIgnoreCase))
            {
                _library.CurrentInstanceKey = null;
            }
            if (_scanned.TryGetValue(instance.FolderId, out var scanned))
            {
                _scanned[instance.FolderId] = scanned.Where(candidate => !string.Equals(candidate.Key, instance.Key, StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveMetadataAsync(MinecraftInstance instance, string? displayName, string? description, bool isFavorite, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            var value = GetOverride(instance);
            value.DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
            value.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
            value.IsFavorite = isFavorite;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public InstanceSettings GetSettings(MinecraftInstance instance)
    {
        if (_library is null || !_library.Instances.TryGetValue(instance.Key, out var value) || value is null)
        {
            return new InstanceSettings();
        }

        return value.Settings ??= new InstanceSettings();
    }

    public async Task SaveSettingsAsync(MinecraftInstance instance, InstanceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            GetOverride(instance).Settings = settings;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RenameLegacyProfileAsync(Guid profileId, string name, CancellationToken cancellationToken = default)
    {
        var normalized = name.Trim();
        if (normalized.Length is < 1 or > 40) throw new ArgumentException("旧版条目名称需要在 1 到 40 个字符之间。", nameof(name));
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            var profile = _library.LegacyProfiles.FirstOrDefault(item => item.Id == profileId)
                ?? throw new InvalidOperationException("找不到旧版条目。");
            profile.Name = normalized;
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveLegacyProfileAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _library ??= await _store.LoadAsync(cancellationToken);
            _library.LegacyProfiles.RemoveAll(item => item.Id == profileId);
            await _store.SaveAsync(_library, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private InstanceOverride GetOverride(MinecraftInstance instance)
    {
        if (!_library!.Instances.TryGetValue(instance.Key, out var value))
        {
            value = new InstanceOverride();
            _library.Instances[instance.Key] = value;
        }

        return value;
    }

    private static string InferIcon(MinecraftInstance instance)
    {
        if (instance.Loader.Contains("NeoForge", StringComparison.OrdinalIgnoreCase)) return "neoforge";
        if (instance.Loader.Contains("Forge", StringComparison.OrdinalIgnoreCase)) return "forge";
        if (instance.Loader.Contains("Fabric", StringComparison.OrdinalIgnoreCase)) return "fabric";
        if (instance.Loader.Contains("Quilt", StringComparison.OrdinalIgnoreCase)) return "quilt";
        if (instance.Loader.Contains("LiteLoader", StringComparison.OrdinalIgnoreCase)) return "liteloader";
        if (instance.Loader.Equals("原版", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(instance.OptiFineVersion)) return "optifine";
        return "vanilla";
    }

    private static string NormalizeIcon(string icon) => icon.Trim().ToLowerInvariant() switch
    {
        "vanilla" or "forge" or "neoforge" or "fabric" or "quilt" or "liteloader" or "optifine" => icon.Trim().ToLowerInvariant(),
        _ => "vanilla"
    };

    private MinecraftInstance? ResolveCurrentInstanceCore(IReadOnlyList<MinecraftInstance> instances)
    {
        var currentKey = _library?.CurrentInstanceKey;
        if (!string.IsNullOrWhiteSpace(currentKey))
        {
            var selected = instances.FirstOrDefault(instance => string.Equals(instance.Key, currentKey, StringComparison.OrdinalIgnoreCase));
            if (selected is not null) return selected;
        }

        var usable = instances.Where(instance => !instance.IsBroken).ToArray();
        if (usable.Length == 0) return null;

        var lastLaunched = usable
            .Where(instance => GetLastLaunchedAt(instance) is not null)
            .OrderByDescending(instance => GetLastLaunchedAt(instance))
            .ThenBy(instance => GetDisplayName(instance), StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault();
        if (lastLaunched is not null) return lastLaunched;

        var favorite = usable
            .Where(IsFavorite)
            .OrderBy(instance => GetDisplayName(instance), StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault();
        return favorite ?? usable.OrderBy(instance => GetDisplayName(instance), StringComparer.CurrentCultureIgnoreCase).First();
    }

    private async Task<MinecraftInstance?> EnsureCurrentInstanceCoreAsync(IReadOnlyList<MinecraftInstance> instances, CancellationToken cancellationToken)
    {
        var before = _library!.CurrentInstanceKey;
        var resolved = ResolveCurrentInstanceCore(instances);
        var after = resolved?.Key;
        if (!string.Equals(before, after, StringComparison.OrdinalIgnoreCase))
        {
            _library.CurrentInstanceKey = after;
            await _store.SaveAsync(_library, cancellationToken);
        }

        return resolved;
    }

    private static string? NormalizeExistingDirectory(string path)
    {
        try
        {
            var normalized = JsonInstanceLibraryStore.NormalizePath(path);
            return Directory.Exists(normalized) ? normalized : null;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsWithin(string path, string root)
    {
        var normalizedPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private async Task ScanFoldersCoreAsync(CancellationToken cancellationToken)
    {
        var tasks = _library!.Folders.Select(async folder =>
        {
            try
            {
                return (folder.Id, Instances: await _scanner.ScanAsync(folder, cancellationToken));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PathTooLongException)
            {
                return (folder.Id, Instances: (IReadOnlyList<MinecraftInstance>)[]);
            }
        }).ToArray();
        var results = await Task.WhenAll(tasks);
        _scanned.Clear();
        foreach (var result in results) _scanned[result.Id] = result.Instances;
    }

    private IReadOnlyList<MinecraftInstance> AllInstancesCore() =>
        GetGameFolders()
            .SelectMany(folder => _scanned.TryGetValue(folder.Id, out var instances) ? instances : [])
            .OrderBy(instance => GetDisplayName(instance), StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    private string MakeUniqueName(string name)
    {
        var suffix = 2;
        var candidate = name;
        while (_library!.Folders.Any(folder => string.Equals(folder.DisplayName, candidate, StringComparison.OrdinalIgnoreCase)))
            candidate = $"{name} ({suffix++})";
        return candidate;
    }

    private static string? NormalizeCandidate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var path = JsonInstanceLibraryStore.NormalizePath(raw);
            if (string.Equals(Path.GetFileName(path), "versions", StringComparison.OrdinalIgnoreCase))
                path = JsonInstanceLibraryStore.NormalizePath(Directory.GetParent(path)?.FullName ?? path);
            if (Directory.Exists(Path.Combine(path, "versions"))) return path;
            var child = Path.Combine(path, ".minecraft");
            if (Directory.Exists(Path.Combine(child, "versions"))) return JsonInstanceLibraryStore.NormalizePath(child);
            if (Directory.Exists(path) && JsonInstanceLibraryStore.DefaultFolderName(path) == ".minecraft") return path;
            if (Directory.Exists(path)) return path;
        }
        catch (ArgumentException)
        {
        }

        return null;
    }
}
