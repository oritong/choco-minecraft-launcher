using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class JsonInstanceLibraryStore
{
    private readonly string _filePath;
    private readonly string _legacyPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public JsonInstanceLibraryStore(string filePath, string legacyPath)
    {
        _filePath = filePath;
        _legacyPath = legacyPath;
    }

    public async Task<InstanceLibrary> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(_filePath))
            {
                var loaded = await ReadAsync(_filePath, cancellationToken);
                return Normalize(loaded ?? new InstanceLibrary());
            }

            var migrated = new InstanceLibrary();
            if (File.Exists(_legacyPath))
            {
                try
                {
                    var profiles = await ReadLegacyAsync(cancellationToken);
                    migrated.LegacyProfiles.AddRange(profiles.Select(profile => new LegacyProfile
                    {
                        Id = profile.Id,
                        Name = profile.Name,
                        CreatedAt = profile.CreatedAt
                    }));
                }
                catch (JsonException)
                {
                    // A damaged legacy file must not prevent the new library
                    // from opening. The old file is intentionally preserved.
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            migrated = Normalize(migrated);
            await WriteCoreAsync(migrated, cancellationToken);
            return migrated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(InstanceLibrary library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await WriteCoreAsync(Normalize(library), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<InstanceLibrary?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<InstanceLibrary>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            var backup = path + ".bak";
            if (!File.Exists(backup)) return null;
            try
            {
                await using var stream = File.OpenRead(backup);
                return await JsonSerializer.DeserializeAsync<InstanceLibrary>(stream, JsonOptions, cancellationToken);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private async Task<IReadOnlyList<LauncherProfile>> ReadLegacyAsync(CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(_legacyPath);
        return await JsonSerializer.DeserializeAsync<List<LauncherProfile>>(stream, JsonOptions, cancellationToken) ?? [];
    }

    private async Task WriteCoreAsync(InstanceLibrary library, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("无法确定实例库目录。");
        Directory.CreateDirectory(directory);
        var temporaryPath = _filePath + ".tmp";
        if (File.Exists(_filePath))
        {
            File.Copy(_filePath, _filePath + ".bak", true);
        }

        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, library, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, _filePath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static InstanceLibrary Normalize(InstanceLibrary library)
    {
        library.SchemaVersion = 3;
        library.CurrentInstanceKey = string.IsNullOrWhiteSpace(library.CurrentInstanceKey)
            ? null
            : library.CurrentInstanceKey.Trim();
        library.Folders ??= [];
        var normalizedInstances = new Dictionary<string, InstanceOverride>(StringComparer.OrdinalIgnoreCase);
        if (library.Instances is not null)
        {
            foreach (var pair in library.Instances)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null) continue;
                pair.Value.Icon ??= new InstanceIcon();
                pair.Value.Settings ??= new InstanceSettings();
                MigrateJavaPreference(pair.Value.Settings);
                normalizedInstances[pair.Key] = pair.Value;
            }
        }
        library.Instances = normalizedInstances;
        library.LegacyProfiles ??= [];
        library.Folders = library.Folders
            .Where(folder => folder is not null && !string.IsNullOrWhiteSpace(folder.Path))
            .Select(TryNormalizeFolder)
            .Where(folder => folder is not null)
            .Select(folder => folder!)
            .GroupBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        return library;
    }

    private static void MigrateJavaPreference(InstanceSettings settings)
    {
        if (settings.JavaPreference is not null) return;
        settings.JavaPreference = settings.JavaMode switch
        {
            JavaMode.VersionRange => new JavaPreferenceAuto(settings.JavaVersionRange),
            JavaMode.InstanceBundled => new JavaPreferenceRelative("jre\\bin\\java.exe"),
            JavaMode.CustomPath when !string.IsNullOrWhiteSpace(settings.JavaPath) && Path.IsPathFullyQualified(settings.JavaPath)
                => new JavaPreferenceExist(settings.JavaPath),
            _ => new JavaPreferenceGlobal()
        };
    }

    private static GameFolder? TryNormalizeFolder(GameFolder folder)
    {
        try
        {
            folder.Id = folder.Id == Guid.Empty ? Guid.NewGuid() : folder.Id;
            folder.Path = NormalizePath(folder.Path);
            folder.DisplayName = string.IsNullOrWhiteSpace(folder.DisplayName)
                ? DefaultFolderName(folder.Path)
                : folder.DisplayName.Trim();
            return folder;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    public static string NormalizePath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
            ? full
            : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static string DefaultFolderName(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.Equals(name, ".minecraft", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Directory.GetParent(path)?.Name;
            name = string.IsNullOrWhiteSpace(parent) ? Path.GetPathRoot(path) ?? ".minecraft" : parent;
        }

        if (name.Length > 30) name = name[..29] + "…";
        return string.IsNullOrWhiteSpace(name) ? ".minecraft" : name;
    }
}
