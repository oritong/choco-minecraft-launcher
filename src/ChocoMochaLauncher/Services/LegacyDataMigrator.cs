using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed record LegacyMigrationResult(bool KeptLegacyGameFolder, string? Warning, bool Migrated);

public static class LegacyDataMigrator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static LegacyMigrationResult MigrateIfNeeded(string configRoot, string newDefaultGamePath, string legacyRoot)
    {
        Directory.CreateDirectory(configRoot);
        var newLibraryPath = Path.Combine(configRoot, "library.json");
        var oldLibraryPath = Path.Combine(legacyRoot, "library.json");
        var oldDefaultPath = Path.Combine(legacyRoot, "game");
        var keptOldGame = false;
        var migrated = false;
        string? warning = null;

        if (!File.Exists(newLibraryPath) && File.Exists(oldLibraryPath))
        {
            byte[]? oldBytes = null;
            try
            {
                oldBytes = File.ReadAllBytes(oldLibraryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                warning = "旧实例库读取失败，原文件已保留";
            }

            InstanceLibrary? library = null;
            if (oldBytes is not null)
            {
                try
                {
                    library = JsonSerializer.Deserialize<InstanceLibrary>(oldBytes, JsonOptions) ?? new InstanceLibrary();
                }
                catch (JsonException)
                {
                    warning = "旧实例库读取失败，原文件已保留";
                }
            }

            if (library is not null)
            {
                library.Folders ??= [];
                library.LegacyProfiles ??= [];
                ImportLegacyProfiles(library, Path.Combine(legacyRoot, "instances.json"));
                var oldDefault = NormalizeOrOriginal(oldDefaultPath);
                var oldFolder = library.Folders.FirstOrDefault(folder => SamePath(folder.Path, oldDefault));
                var oldHasInstances = HasVersionDirectories(Path.Combine(oldDefaultPath, "versions"));
                if (oldFolder is not null)
                {
                    if (oldHasInstances)
                    {
                        keptOldGame = true;
                        oldFolder.DisplayName = "旧版游戏目录（AppData）";
                        oldFolder.SortOrder = library.Folders.Count == 0 ? 0 : library.Folders.Max(item => item.SortOrder) + 1;
                    }
                    else
                    {
                        var prefix = oldFolder.Id.ToString("N") + "/";
                        library.Folders.Remove(oldFolder);
                        if (library.CurrentInstanceKey?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
                            library.CurrentInstanceKey = null;
                    }
                }

                var newDefault = NormalizeOrOriginal(newDefaultGamePath);
                if (!library.Folders.Any(folder => SamePath(folder.Path, newDefault)))
                {
                    library.Folders.Add(new GameFolder
                    {
                        Path = newDefault,
                        DisplayName = "默认目录",
                        SortOrder = -1
                    });
                }

                WriteAtomic(newLibraryPath, JsonSerializer.SerializeToUtf8Bytes(library, JsonOptions));
                migrated = true;
            }
        }
        else if (!File.Exists(newLibraryPath))
        {
            var empty = new InstanceLibrary();
            ImportLegacyProfiles(empty, Path.Combine(legacyRoot, "instances.json"));
            if (HasVersionDirectories(Path.Combine(oldDefaultPath, "versions")))
            {
                empty.Folders.Add(new GameFolder
                {
                    Path = NormalizeOrOriginal(oldDefaultPath),
                    DisplayName = "旧版游戏目录（AppData）",
                    SortOrder = 0
                });
                keptOldGame = true;
            }
            empty.Folders.Add(new GameFolder
            {
                Path = NormalizeOrOriginal(newDefaultGamePath),
                DisplayName = "默认目录",
                SortOrder = -1
            });
            WriteAtomic(newLibraryPath, JsonSerializer.SerializeToUtf8Bytes(empty, JsonOptions));
            migrated = keptOldGame;
        }

        CopyIfMissing(Path.Combine(legacyRoot, "settings.json"), Path.Combine(configRoot, "settings.json"));
        CopyIfMissing(Path.Combine(legacyRoot, "instances.json"), Path.Combine(configRoot, "instances.json"));

        var marker = Path.Combine(configRoot, "migration.json");
        if (migrated && !File.Exists(marker))
        {
            var data = new
            {
                from = legacyRoot,
                to = LauncherPaths.LauncherRoot,
                migratedAt = DateTimeOffset.Now,
                keptLegacyGameFolder = keptOldGame
            };
            WriteAtomic(marker, JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions));
        }

        return new LegacyMigrationResult(keptOldGame, warning, migrated);
    }

    private static void CopyIfMissing(string source, string destination)
    {
        if (File.Exists(source) && !File.Exists(destination))
        {
            try { File.Copy(source, destination, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void ImportLegacyProfiles(InstanceLibrary library, string path)
    {
        if (!File.Exists(path) || library.LegacyProfiles.Count > 0) return;
        try
        {
            var profiles = JsonSerializer.Deserialize<List<LauncherProfile>>(File.ReadAllBytes(path), JsonOptions) ?? [];
            library.LegacyProfiles.AddRange(profiles.Select(profile => new LegacyProfile
            {
                Id = profile.Id,
                Name = profile.Name,
                CreatedAt = profile.CreatedAt
            }));
        }
        catch (JsonException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool HasVersionDirectories(string path)
    {
        if (!Directory.Exists(path)) return false;
        try { return Directory.EnumerateDirectories(path).Any(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PathTooLongException)
        {
            return true;
        }
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        var temp = path + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(NormalizeOrOriginal(left), right, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeOrOriginal(string path)
    {
        try { return JsonInstanceLibraryStore.NormalizePath(path); }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        { return path; }
    }
}
