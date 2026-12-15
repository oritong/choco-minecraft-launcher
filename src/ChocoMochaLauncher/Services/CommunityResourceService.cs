using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public static class CommunityFileNameFormatter
{
    public static string Format(CommunityFile file, string? translatedTitle, int format, CommunityResourceType type)
    {
        var original = Sanitize(file.FileName, type == CommunityResourceType.Mod);
        var title = Sanitize(translatedTitle ?? string.Empty, false);
        if (string.IsNullOrWhiteSpace(title) || string.Equals(title, file.FileName, StringComparison.OrdinalIgnoreCase)) return Limit(original);
        var extension = Path.GetExtension(original);
        var stem = extension.Length == 0 ? original : original[..^extension.Length];
        var value = format switch
        {
            0 => $"【{title}】{original}",
            1 => $"[{title}] {original}",
            2 => $"{title}-{original}",
            3 => $"{original}-{title}",
            _ => original
        };
        return Limit(value, extension, stem, title, format);
    }

    private static string Sanitize(string value, bool replaceTilde)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Where(character => !char.IsControl(character) && !invalid.Contains(character)).ToArray();
        var result = new string(chars).Trim().TrimEnd('.');
        return replaceTilde ? result.Replace('~', '-') : result;
    }

    private static string Limit(string value, string extension = "", string stem = "", string title = "", int format = 4)
    {
        if (value.Length <= 180) return value;
        var suffix = extension;
        var keep = Math.Max(1, 180 - suffix.Length);
        var baseName = format switch
        {
            0 => $"【{title}】{stem}",
            1 => $"[{title}] {stem}",
            2 => $"{title}-{stem}",
            3 => $"{stem}-{title}",
            _ => stem
        };
        return (baseName.Length > keep ? baseName[..keep].TrimEnd() : baseName) + suffix;
    }
}

public sealed class CommunityResourceInstaller
{
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;

    public CommunityResourceInstaller(DownloadTransport transport, DownloadSettingsStore settings)
    {
        _transport = transport;
        _settings = settings;
    }

    public async Task<string> DownloadOnlyAsync(
        CommunityFile file,
        string directory,
        CommunityResourceType type,
        string? translatedTitle = null,
        Action<long, long?, string?>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateFile(file);
        var name = CommunityFileNameFormatter.Format(file, translatedTitle, _settings.Current.FileNameFormat, type);
        Directory.CreateDirectory(directory);
        var destination = GetUniqueDestination(Path.Combine(directory, name), file.Hashes);
        var expectedHash = GetPreferredHash(file.Hashes);
        var urls = new List<string>();
        if (_settings.Current.FileSource == DownloadPolicy.PreferMirror && !string.IsNullOrWhiteSpace(file.MirrorUrl)) urls.Add(file.MirrorUrl);
        urls.Add(file.DownloadUrl);
        if (_settings.Current.FileSource != DownloadPolicy.PreferOfficial && !string.IsNullOrWhiteSpace(file.MirrorUrl) && !urls.Contains(file.MirrorUrl, StringComparer.OrdinalIgnoreCase)) urls.Add(file.MirrorUrl);
        Exception? last = null;
        foreach (var address in urls)
        {
            try
            {
                if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException("资源下载链接无效或不是 HTTPS。");
                var transportPolicy = string.Equals(address, file.DownloadUrl, StringComparison.OrdinalIgnoreCase)
                    ? _settings.Current.FileSource
                    : DownloadPolicy.PreferOfficial;
                await _transport.DownloadFileAsync(uri, DownloadCategory.Files, transportPolicy,
                    destination, expectedHash.Value, file.Size > 0 ? file.Size : null, progress, cancellationToken,
                    expectedHashAlgorithm: expectedHash.Algorithm);
                last = null;
                break;
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException)
            {
                last = exception;
                TryDelete(destination + ".part");
            }
        }
        if (last is not null) throw new IOException($"资源下载失败：{last.Message}", last);
        return destination;
    }

    public async Task<string> InstallAsync(CommunityFile file, string instanceRoot, CommunityResourceType type, string? translatedTitle = null, string? worldName = null, Action<long, long?, string?>? progress = null, CancellationToken cancellationToken = default)
    {
        if (type == CommunityResourceType.DataPack && !string.Equals(Path.GetExtension(file.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("数据包必须是 ZIP；该文件只能使用“仅下载”。");
        var targetDirectory = ResolveTarget(instanceRoot, type, worldName);
        var destination = await DownloadOnlyAsync(file, targetDirectory, type, translatedTitle, progress, cancellationToken);
        var recordPath = Path.Combine(Path.GetFullPath(instanceRoot), ".choco", "resource-installs.json");
        Directory.CreateDirectory(Path.GetDirectoryName(recordPath)!);
        List<ResourceInstallRecord> records = [];
        if (File.Exists(recordPath))
        {
            try { records = JsonSerializer.Deserialize<List<ResourceInstallRecord>>(await File.ReadAllTextAsync(recordPath, cancellationToken)) ?? []; }
            catch (JsonException) { throw new InvalidDataException("安装记录文件损坏；未覆盖该文件。请先备份并修复 .choco/resource-installs.json。"); }
        }
        var relativePath = Path.GetRelativePath(instanceRoot, destination);
        var expectedHash = GetPreferredHash(file.Hashes);
        records.RemoveAll(item => item.FileId == file.FileId && item.Type == type.ToString() && item.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));
        records.Add(new ResourceInstallRecord(file.ProviderId, file.ProjectId, file.FileId, file.FileName, type.ToString(), relativePath,
            expectedHash.Algorithm.Equals("sha1", StringComparison.OrdinalIgnoreCase) ? expectedHash.Value : null, DateTimeOffset.UtcNow));
        var temporary = recordPath + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        File.Move(temporary, recordPath, true);
        return destination;
    }

    public static string ResolveTarget(string instanceRoot, CommunityResourceType type, string? worldName = null)
    {
        if (string.IsNullOrWhiteSpace(instanceRoot)) throw new ArgumentException("实例路径不能为空。", nameof(instanceRoot));
        var relative = type switch
        {
            CommunityResourceType.Mod => "mods",
            CommunityResourceType.ResourcePack => "resourcepacks",
            CommunityResourceType.ShaderPack => "shaderpacks",
            CommunityResourceType.DataPack when !string.IsNullOrWhiteSpace(worldName) => Path.Combine("saves", worldName, "datapacks"),
            CommunityResourceType.DataPack => throw new InvalidOperationException("安装数据包前必须选择存档。"),
            _ => throw new ArgumentException("整合包必须安装到新实例。", nameof(type))
        };
        var root = Path.GetFullPath(instanceRoot);
        var target = Path.GetFullPath(Path.Combine(root, relative));
        if (!target.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("资源目标路径越界。");
        return target;
    }

    public static IReadOnlyList<string> FindWorlds(string instanceRoot)
    {
        var saves = Path.Combine(instanceRoot, "saves");
        if (!Directory.Exists(saves)) return [];
        return Directory.EnumerateDirectories(saves)
            .Where(path => File.Exists(Path.Combine(path, "level.dat")))
            .OrderByDescending(Directory.GetLastWriteTimeUtc)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name))!
            .ToArray()!;
    }

    private static string GetUniqueDestination(string path, IReadOnlyList<HashValue> hashes)
    {
        if (!File.Exists(path)) return path;
        var expectedSha1 = hashes.FirstOrDefault(hash => hash.Algorithm.Equals("sha1", StringComparison.OrdinalIgnoreCase))?.Value;
        var expectedSha512 = hashes.FirstOrDefault(hash => hash.Algorithm.Equals("sha512", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!string.IsNullOrWhiteSpace(expectedSha1) || !string.IsNullOrWhiteSpace(expectedSha512))
        {
            using var stream = File.OpenRead(path);
            if (expectedSha1 is not null && Convert.ToHexString(SHA1.HashData(stream)).Equals(expectedSha1, StringComparison.OrdinalIgnoreCase)) return path;
            stream.Position = 0;
            if (expectedSha512 is not null && Convert.ToHexString(SHA512.HashData(stream)).Equals(expectedSha512, StringComparison.OrdinalIgnoreCase)) return path;
        }
        var directory = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var index = 2; index < 10_000; index++)
        {
            var candidate = Path.Combine(directory, $"{stem} ({index}){extension}");
            if (!File.Exists(candidate)) return candidate;
        }
        throw new IOException("无法为同名资源生成新文件名。");
    }

    private static void ValidateFile(CommunityFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!Uri.TryCreate(file.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("资源下载链接无效或不是 HTTPS。");
        if (file.Size < 0 || file.Size > 2L * 1024 * 1024 * 1024)
            throw new InvalidDataException("资源文件大小超出允许范围。");
        if (string.IsNullOrWhiteSpace(file.FileName) || file.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || file.FileName is "." or "..")
            throw new InvalidDataException("资源文件名无效。");
        _ = GetPreferredHash(file.Hashes);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static HashValue GetPreferredHash(IReadOnlyList<HashValue> hashes)
    {
        foreach (var algorithm in new[] { "sha1", "sha512", "sha256", "md5" })
        {
            var hash = hashes.FirstOrDefault(item => item.Algorithm.Equals(algorithm, StringComparison.OrdinalIgnoreCase));
            if (hash is not null) return hash;
        }
        throw new InvalidDataException("资源没有受支持的哈希，无法验证下载内容。");
    }

    private sealed record ResourceInstallRecord(string ProviderId, string ProjectId, string FileId, string OriginalFileName, string Type, string RelativePath, string? Sha1, DateTimeOffset InstalledAt);
}
