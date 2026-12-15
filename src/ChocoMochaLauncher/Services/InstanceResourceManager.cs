using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public static class InstanceResourceManager
{
    private const long MaxMetadataEntryBytes = 256 * 1024;
    private static readonly HashSet<string> IgnoredDuplicateModIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "minecraft",
        "java",
        "fabricloader",
        "fabric-api",
        "forge",
        "neoforge",
        "quilt_loader"
    };

    public static InstanceFolderKind MapFolderKind(InstanceResourceKind kind) => kind switch
    {
        InstanceResourceKind.Mods => InstanceFolderKind.Mods,
        InstanceResourceKind.ResourcePacks => InstanceFolderKind.ResourcePacks,
        InstanceResourceKind.ShaderPacks => InstanceFolderKind.ShaderPacks,
        InstanceResourceKind.Saves => InstanceFolderKind.Saves,
        _ => InstanceFolderKind.Mods
    };

    public static InstanceResourceScanResult Scan(
        InstanceCatalog catalog,
        MinecraftInstance instance,
        InstanceResourceKind kind)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(instance);

        var folder = catalog.ResolveInstanceFolder(instance, MapFolderKind(kind));
        if (string.IsNullOrWhiteSpace(folder))
            return new InstanceResourceScanResult(kind, null, [], [], "实例目录不存在或已损坏。");

        if (!Directory.Exists(folder))
            return new InstanceResourceScanResult(kind, folder, [], []);

        var items = kind switch
        {
            InstanceResourceKind.Mods => ScanMods(folder),
            InstanceResourceKind.ResourcePacks => ScanPacks(folder, kind),
            InstanceResourceKind.ShaderPacks => ScanPacks(folder, kind),
            InstanceResourceKind.Saves => ScanSaves(folder),
            _ => []
        };

        var duplicates = new List<string>();
        if (kind == InstanceResourceKind.Mods)
        {
            var modCounts = items
                .Where(item => item.IsEnabled && !string.IsNullOrWhiteSpace(item.ModId) && !IgnoredDuplicateModIds.Contains(item.ModId!))
                .GroupBy(item => item.ModId!, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (modCounts.Length > 0)
            {
                duplicates.AddRange(modCounts);
                var dupSet = new HashSet<string>(modCounts, StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i].IsEnabled && items[i].ModId is { Length: > 0 } modId && dupSet.Contains(modId))
                        items[i] = items[i] with { IsDuplicateModId = true };
                }
            }
        }

        var ordered = items
            .OrderByDescending(item => item.IsEnabled)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new InstanceResourceScanResult(kind, folder, ordered, duplicates);
    }

    public static string ToggleEnable(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            throw new ArgumentException("文件路径不能为空。", nameof(fullPath));

        var resolved = Path.GetFullPath(fullPath);
        if (!File.Exists(resolved))
            throw new FileNotFoundException("找不到目标文件，可能已被移动或删除。", resolved);

        string target;
        if (resolved.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)
            || resolved.EndsWith(".zip.disabled", StringComparison.OrdinalIgnoreCase))
        {
            target = resolved[..^".disabled".Length];
        }
        else if (resolved.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
            || resolved.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            target = resolved + ".disabled";
        }
        else
        {
            throw new InvalidOperationException("当前类型不支持启用/禁用切换。");
        }

        if (File.Exists(target))
            throw new InvalidOperationException($"目标文件名已存在，无法切换状态：{Path.GetFileName(target)}");

        File.Move(resolved, target);
        return target;
    }

    public static void DeleteToRecycleBin(InstanceResourceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var resolved = Path.GetFullPath(item.FullPath);
        if (item.IsDirectory)
        {
            if (!Directory.Exists(resolved)) return;
            FileSystem.DeleteDirectory(resolved, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        else
        {
            if (!File.Exists(resolved)) return;
            FileSystem.DeleteFile(resolved, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
    }

    private static List<InstanceResourceItem> ScanMods(string folder)
    {
        var list = new List<InstanceResourceItem>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            var enabled = name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
            var disabled = name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase);
            if (!enabled && !disabled) continue;

            var info = new FileInfo(file);
            var meta = TryReadModMetadata(file);
            var cleanFileDisplay = StripExtension(name, enabled ? ".jar" : ".jar.disabled");
            list.Add(new InstanceResourceItem(
                file,
                InstanceResourceKind.Mods,
                name,
                string.IsNullOrWhiteSpace(meta.DisplayName) ? cleanFileDisplay : meta.DisplayName!,
                meta.ModId,
                meta.Version,
                meta.LoaderHint,
                meta.Description,
                enabled,
                true,
                info.Length,
                info.LastWriteTime,
                file,
                false));
        }
        return list;
    }

    private static List<InstanceResourceItem> ScanPacks(string folder, InstanceResourceKind kind)
    {
        var list = new List<InstanceResourceItem>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            var enabled = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            var disabled = name.EndsWith(".zip.disabled", StringComparison.OrdinalIgnoreCase);
            if (!enabled && !disabled) continue;

            var info = new FileInfo(file);
            var description = kind == InstanceResourceKind.ResourcePacks ? TryReadPackDescriptionFromZip(file) : null;
            list.Add(new InstanceResourceItem(
                file,
                kind,
                name,
                StripExtension(name, enabled ? ".zip" : ".zip.disabled"),
                null,
                null,
                "ZIP 压缩包",
                description,
                enabled,
                true,
                info.Length,
                info.LastWriteTime,
                file,
                false));
        }

        foreach (var dir in Directory.EnumerateDirectories(folder))
        {
            var dirInfo = new DirectoryInfo(dir);
            var description = kind == InstanceResourceKind.ResourcePacks
                ? TryReadPackDescriptionFromFile(Path.Combine(dir, "pack.mcmeta"))
                : null;
            list.Add(new InstanceResourceItem(
                dir,
                kind,
                dirInfo.Name,
                dirInfo.Name,
                null,
                null,
                "文件夹",
                description,
                true,
                false,
                0,
                dirInfo.LastWriteTime,
                dir,
                true));
        }
        return list;
    }

    private static List<InstanceResourceItem> ScanSaves(string folder)
    {
        var list = new List<InstanceResourceItem>();
        foreach (var dir in Directory.EnumerateDirectories(folder))
        {
            var dirInfo = new DirectoryInfo(dir);
            var hasLevelDat = File.Exists(Path.Combine(dir, "level.dat"));
            list.Add(new InstanceResourceItem(
                dir,
                InstanceResourceKind.Saves,
                dirInfo.Name,
                dirInfo.Name,
                null,
                null,
                hasLevelDat ? "世界存档" : "文件夹（缺少 level.dat）",
                hasLevelDat ? $"最后保存：{dirInfo.LastWriteTime:yyyy-MM-dd HH:mm}" : "未检测到 level.dat，可能不是完整存档",
                true,
                false,
                TryGetDirectoryTopLevelBytes(dir),
                dirInfo.LastWriteTime,
                dir,
                true));
        }
        return list;
    }

    private static long TryGetDirectoryTopLevelBytes(string dir)
    {
        try
        {
            long sum = 0;
            foreach (var file in Directory.EnumerateFiles(dir))
                sum += new FileInfo(file).Length;
            var region = Path.Combine(dir, "region");
            if (Directory.Exists(region))
            {
                foreach (var file in Directory.EnumerateFiles(region))
                    sum += new FileInfo(file).Length;
            }
            return sum;
        }
        catch { return 0; }
    }

    private static (string? ModId, string? DisplayName, string? Version, string? LoaderHint, string? Description) TryReadModMetadata(string jarPath)
    {
        try
        {
            using var stream = new FileStream(jarPath, System.IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

            var fabric = archive.GetEntry("fabric.mod.json");
            if (fabric is not null && fabric.Length <= MaxMetadataEntryBytes)
                return ParseFabricModJson(fabric);

            var quilt = archive.GetEntry("quilt.mod.json");
            if (quilt is not null && quilt.Length <= MaxMetadataEntryBytes)
                return ParseQuiltModJson(quilt);

            var neo = archive.GetEntry("META-INF/neoforge.mods.toml");
            if (neo is not null && neo.Length <= MaxMetadataEntryBytes)
                return ParseModsToml(neo, archive.GetEntry("META-INF/MANIFEST.MF"), "NeoForge");

            var forge = archive.GetEntry("META-INF/mods.toml");
            if (forge is not null && forge.Length <= MaxMetadataEntryBytes)
                return ParseModsToml(forge, archive.GetEntry("META-INF/MANIFEST.MF"), "Forge");

            var legacy = archive.GetEntry("mcmod.info");
            if (legacy is not null && legacy.Length <= MaxMetadataEntryBytes)
                return ParseMcmodInfo(legacy);
        }
        catch { }
        return default;
    }

    private static (string?, string?, string?, string?, string?) ParseFabricModJson(ZipArchiveEntry entry)
    {
        using var doc = ReadJson(entry);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) return default;
        var root = doc.RootElement;
        return (
            GetString(root, "id"),
            GetString(root, "name"),
            GetString(root, "version"),
            "Fabric",
            CleanDescription(GetString(root, "description")));
    }

    private static (string?, string?, string?, string?, string?) ParseQuiltModJson(ZipArchiveEntry entry)
    {
        using var doc = ReadJson(entry);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) return default;
        if (!doc.RootElement.TryGetProperty("quilt_loader", out var ql) || ql.ValueKind != JsonValueKind.Object)
            return default;
        string? name = null;
        string? desc = null;
        if (ql.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
        {
            name = GetString(meta, "name");
            desc = CleanDescription(GetString(meta, "description"));
        }
        return (GetString(ql, "id"), name, GetString(ql, "version"), "Quilt", desc);
    }

    private static (string?, string?, string?, string?, string?) ParseMcmodInfo(ZipArchiveEntry entry)
    {
        using var doc = ReadJson(entry);
        if (doc is null) return default;
        JsonElement item = default;
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
            item = doc.RootElement[0];
        else if (doc.RootElement.ValueKind == JsonValueKind.Object
            && doc.RootElement.TryGetProperty("modList", out var list)
            && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0)
            item = list[0];
        else
            return default;

        return (
            GetString(item, "modid"),
            GetString(item, "name"),
            GetString(item, "version"),
            "Forge",
            CleanDescription(GetString(item, "description")));
    }

    private static (string?, string?, string?, string?, string?) ParseModsToml(ZipArchiveEntry tomlEntry, ZipArchiveEntry? manifestEntry, string loader)
    {
        var text = ReadEntryText(tomlEntry);
        if (string.IsNullOrWhiteSpace(text)) return default;

        string? modId = null;
        string? displayName = null;
        string? version = null;
        string? description = null;
        var inModsTable = false;

        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i].TrimEnd('\r');
            var line = StripTomlComment(rawLine).Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (line.StartsWith('['))
            {
                inModsTable = line.Equals("[[mods]]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inModsTable) continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var rawValue = line[(eq + 1)..].Trim();
            var value = ReadTomlValue(lines, ref i, rawValue);
            if (key.Equals("modId", StringComparison.OrdinalIgnoreCase) && modId is null) modId = value;
            else if (key.Equals("displayName", StringComparison.OrdinalIgnoreCase) && displayName is null) displayName = value;
            else if (key.Equals("version", StringComparison.OrdinalIgnoreCase) && version is null) version = value;
            else if (key.Equals("description", StringComparison.OrdinalIgnoreCase) && description is null) description = value;
        }

        if (version is not null && version.Contains("${file.jarVersion}", StringComparison.OrdinalIgnoreCase))
            version = TryReadManifestVersion(manifestEntry) ?? version;

        return (modId, displayName, version, loader, CleanDescription(description));
    }

    private static string? TryReadManifestVersion(ZipArchiveEntry? entry)
    {
        if (entry is null || entry.Length > MaxMetadataEntryBytes) return null;
        var text = ReadEntryText(entry);
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("Implementation-Version:", StringComparison.OrdinalIgnoreCase))
                return line["Implementation-Version:".Length..].Trim();
        }
        return null;
    }

    private static string? TryReadPackDescriptionFromZip(string zipPath)
    {
        try
        {
            using var stream = new FileStream(zipPath, System.IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var entry = archive.GetEntry("pack.mcmeta");
            if (entry is null || entry.Length > MaxMetadataEntryBytes) return null;
            using var doc = ReadJson(entry);
            return ExtractPackDescription(doc);
        }
        catch { return null; }
    }

    private static string? TryReadPackDescriptionFromFile(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxMetadataEntryBytes) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            return ExtractPackDescription(doc);
        }
        catch { return null; }
    }

    private static string? ExtractPackDescription(JsonDocument? doc)
    {
        if (doc is null || !doc.RootElement.TryGetProperty("pack", out var pack) || pack.ValueKind != JsonValueKind.Object)
            return null;
        if (!pack.TryGetProperty("description", out var desc)) return null;
        if (desc.ValueKind == JsonValueKind.String) return CleanDescription(desc.GetString());
        if (desc.ValueKind == JsonValueKind.Object && desc.TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String)
            return CleanDescription(textProp.GetString());
        return null;
    }

    private static JsonDocument? ReadJson(ZipArchiveEntry entry)
    {
        try
        {
            using var stream = entry.Open();
            return JsonDocument.Parse(stream);
        }
        catch { return null; }
    }

    private static string ReadEntryText(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string? GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string StripTomlComment(string line)
    {
        var inSingle = false;
        var inDouble = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '\'' && !inDouble) inSingle = !inSingle;
            else if (c == '"' && !inSingle && (i == 0 || line[i - 1] != '\\')) inDouble = !inDouble;
            else if (c == '#' && !inSingle && !inDouble) return line[..i];
        }
        return line;
    }

    private static string ReadTomlValue(string[] lines, ref int index, string rawValue)
    {
        var delimiter = rawValue.StartsWith("'''", StringComparison.Ordinal) ? "'''"
            : rawValue.StartsWith("\"\"\"", StringComparison.Ordinal) ? "\"\"\""
            : null;
        if (delimiter is not null)
        {
            var afterOpen = rawValue[3..];
            var inlineClose = afterOpen.IndexOf(delimiter, StringComparison.Ordinal);
            if (inlineClose >= 0)
                return afterOpen[..inlineClose].Trim();

            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(afterOpen))
                sb.AppendLine(afterOpen);
            while (index + 1 < lines.Length)
            {
                index++;
                var next = lines[index].TrimEnd('\r');
                var closeIdx = next.IndexOf(delimiter, StringComparison.Ordinal);
                if (closeIdx >= 0)
                {
                    if (closeIdx > 0) sb.Append(next[..closeIdx]);
                    break;
                }
                sb.AppendLine(next);
            }
            return sb.ToString().Trim();
        }
        return UnquoteTomlValue(rawValue);
    }

    private static string UnquoteTomlValue(string value)
    {
        if (value is "'''" or "\"\"\"") return string.Empty;
        if (value.StartsWith("'''") && value.EndsWith("'''") && value.Length >= 6) return value[3..^3].Trim();
        if (value.StartsWith("\"\"\"") && value.EndsWith("\"\"\"") && value.Length >= 6) return value[3..^3].Trim();
        if ((value.StartsWith('"') && value.EndsWith('"')) || (value.StartsWith('\'') && value.EndsWith('\'')))
            return value.Length >= 2 ? value[1..^1] : value;
        return value;
    }

    private static string? CleanDescription(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var collapsed = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return collapsed.Length > 160 ? collapsed[..157] + "..." : collapsed;
    }

    private static string StripExtension(string fileName, string suffix) =>
        fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? fileName[..^suffix.Length]
            : fileName;
}
