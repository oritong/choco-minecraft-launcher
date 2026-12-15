using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed record ModpackInstallRequest(string GameRoot, string ArchivePath, string InstanceName);
public sealed record ModpackDownload(
    string Path,
    IReadOnlyList<string> Urls,
    string? Sha1,
    string? Sha512,
    long? Size,
    string? Md5 = null,
    int? CurseForgeProjectId = null,
    int? CurseForgeFileId = null);
public sealed record ModpackManifest(string Format, string? Name, string? MinecraftVersion, string? Loader, string? LoaderVersion, IReadOnlyList<ModpackDownload> Files);

/// <summary>Imports supported archives into a draft and commits only after all pack files verify.</summary>
public sealed class ModpackInstaller
{
    private const int MaximumEntries = 20_000;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    private const long MaximumEntryBytes = 512L * 1024 * 1024;
    private const int MaximumManifestBytes = 4 * 1024 * 1024;
    private readonly VersionCatalog _versions;
    private readonly GameInstallService _games;
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;
    private readonly LoaderInstallService? _loaders;
    private readonly CurseForgeCatalog? _curseForge;

    public ModpackInstaller(
        VersionCatalog versions,
        GameInstallService games,
        InstanceCatalog instances,
        DownloadTransport transport,
        DownloadSettingsStore settings,
        LoaderInstallService? loaders = null,
        CurseForgeCatalog? curseForge = null)
    {
        _versions = versions;
        _games = games;
        _transport = transport;
        _settings = settings;
        _loaders = loaders;
        _curseForge = curseForge;
        _ = instances;
    }

    public async Task<InstallResult> InstallAsync(ModpackInstallRequest request, Action<long, long?, string?>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(request.ArchivePath)) throw new FileNotFoundException("找不到整合包文件。", request.ArchivePath);
        var manifest = ReadManifest(request.ArchivePath);
        if (string.IsNullOrWhiteSpace(manifest.MinecraftVersion)) throw new InvalidDataException("整合包未声明 Minecraft 版本。");

        var resolvedFiles = await ResolvePackFilesAsync(manifest, cancellationToken);
        var versions = await _versions.GetVersionsAsync(request.GameRoot, cancellationToken);
        var version = versions.FirstOrDefault(item => item.Id.Equals(manifest.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"找不到基础版本 {manifest.MinecraftVersion}。");
        var name = GameInstallService.NormalizeInstanceName(request.InstanceName);
        var knownPackBytes = resolvedFiles.Sum(file => file.Size ?? 0);

        async Task PopulateModpackDraftAsync(string draftDirectory, long baseOffset, long? totalEstimate, CancellationToken token)
        {
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var downloadTargets = resolvedFiles.Select(file =>
            {
                var destination = SafePath(draftDirectory, file.Path);
                if (!seenTargets.Add(destination) || File.Exists(destination))
                    throw new InvalidDataException($"整合包重复声明文件：{file.Path}");
                return (File: file, Destination: destination);
            }).ToArray();

            long packDownloaded = 0;
            if (downloadTargets.Length > 0)
            {
                using var gate = new SemaphoreSlim(4, 4);
                var tasks = downloadTargets.Select(async item =>
                {
                    await gate.WaitAsync(token);
                    try
                    {
                        long lastFile = 0;
                        object fileLock = new();
                        await DownloadPackFileAsync(item.File, item.Destination, (received, _, source) =>
                        {
                            long delta;
                            lock (fileLock)
                            {
                                if (received <= lastFile) return;
                                delta = received - lastFile;
                                lastFile = received;
                            }
                            var sum = Interlocked.Add(ref packDownloaded, delta);
                            progress?.Invoke(baseOffset + sum, totalEstimate, source);
                        }, token);
                    }
                    finally { gate.Release(); }
                }).ToArray();
                await Task.WhenAll(tasks);
            }

            await ApplyOverridesAsync(request.ArchivePath, draftDirectory, manifest.Format, token);
            var metadata = new
            {
                schemaVersion = 1,
                kind = "modpack",
                format = manifest.Format,
                name = manifest.Name,
                minecraftVersion = manifest.MinecraftVersion,
                loader = manifest.Loader,
                loaderVersion = manifest.LoaderVersion,
                source = Path.GetFileName(request.ArchivePath),
                installedAt = DateTimeOffset.UtcNow
            };
            var metadataDirectory = Path.Combine(draftDirectory, ".choco");
            Directory.CreateDirectory(metadataDirectory);
            await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "modpack.json"),
                JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }), token);
        }

        long gameBytes = 0;
        var gameTotal = 0L;

        if (!string.IsNullOrWhiteSpace(manifest.Loader))
        {
            if (_loaders is null)
                throw new NotSupportedException($"已识别整合包加载器 {manifest.Loader} {manifest.LoaderVersion}，但加载器安装服务未配置。");
            var loaderEntry = await _loaders.ResolveLoaderVersionAsync(manifest.Loader, manifest.MinecraftVersion, manifest.LoaderVersion, cancellationToken);
            return await _loaders.InstallAsync(
                new LoaderInstallRequest(request.GameRoot, version, loaderEntry, name),
                (received, total, source) =>
                {
                    gameBytes = Math.Max(gameBytes, received);
                    if (total is > 0) gameTotal = total.Value;
                    progress?.Invoke(gameBytes, gameTotal > 0 ? gameTotal + knownPackBytes : null, source);
                },
                cancellationToken,
                (draftDirectory, token) => PopulateModpackDraftAsync(
                    draftDirectory,
                    gameBytes,
                    gameTotal > 0 ? gameTotal + knownPackBytes : (knownPackBytes > 0 ? gameBytes + knownPackBytes : null),
                    token));
        }

        return await _games.InstallAsync(
            new GameInstallRequest(request.GameRoot, version, name),
            (received, total, source) =>
            {
                gameBytes = Math.Max(gameBytes, received);
                if (total is > 0) gameTotal = total.Value;
                progress?.Invoke(gameBytes, gameTotal > 0 ? gameTotal + knownPackBytes : null, source);
            },
            cancellationToken,
            (draftDirectory, token) => PopulateModpackDraftAsync(
                draftDirectory,
                gameBytes,
                gameTotal > 0 ? gameTotal + knownPackBytes : (knownPackBytes > 0 ? gameBytes + knownPackBytes : null),
                token));
    }

    private async Task<IReadOnlyList<ModpackDownload>> ResolvePackFilesAsync(ModpackManifest manifest, CancellationToken cancellationToken)
    {
        if (manifest.Format != "curseforge" || manifest.Files.All(file => file.Urls.Count > 0))
            return manifest.Files;

        var pendingRefs = manifest.Files
            .Where(file => file.Urls.Count == 0)
            .Select(file => (
                ProjectId: file.CurseForgeProjectId ?? throw new InvalidDataException($"CurseForge 文件项缺少有效的 projectID：{file.Path}"),
                FileId: file.CurseForgeFileId ?? throw new InvalidDataException($"CurseForge 文件项缺少有效的 fileID：{file.Path}")))
            .ToArray();

        if (_curseForge is null)
            throw new InvalidDataException("此 CurseForge 清单只包含项目编号，没有公开下载链接；目录解析服务未配置，无法解析下载地址。");

        var resolvedByFileId = (await _curseForge.ResolveModpackFilesAsync(pendingRefs, cancellationToken))
            .ToDictionary(item => item.FileId);

        var blocked = new List<string>();
        var output = new List<ModpackDownload>(manifest.Files.Count);
        foreach (var file in manifest.Files)
        {
            if (file.Urls.Count > 0)
            {
                output.Add(file);
                continue;
            }
            var fileId = file.CurseForgeFileId!.Value;
            var info = resolvedByFileId[fileId];
            if (string.IsNullOrWhiteSpace(info.DownloadUrl)
                || !Uri.TryCreate(info.DownloadUrl, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps)
            {
                blocked.Add($"{info.FileName} (project {info.ProjectId})");
                continue;
            }
            var safeFileName = SanitizeFileName(info.FileName);
            var folder = info.ClassId switch
            {
                12 => "resourcepacks",
                6552 => "shaderpacks",
                6945 => "datapacks",
                _ => "mods"
            };
            output.Add(new ModpackDownload(
                $"{folder}/{safeFileName}",
                [uri.ToString()],
                info.Sha1,
                null,
                info.Size,
                info.Md5,
                info.ProjectId,
                info.FileId));
        }

        if (blocked.Count > 0)
            throw new InvalidDataException($"以下 CurseForge 文件未允许第三方下载，已停止安装：{string.Join("、", blocked.Take(5))}{(blocked.Count > 5 ? $" 等共 {blocked.Count} 项" : string.Empty)}。");

        return output;
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException($"整合包文件名无效：{fileName}");
        return name;
    }

    public static ModpackManifest ReadManifest(string archivePath)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        ValidateArchive(archive);
        var mrpack = archive.GetEntry("modrinth.index.json");
        if (mrpack is not null)
        {
            using var document = ReadJson(mrpack);
            var root = document.RootElement;
            var dependencies = root.TryGetProperty("dependencies", out var dep) ? dep : default;
            var loader = dependencies.ValueKind == JsonValueKind.Object
                ? dependencies.EnumerateObject()
                    .Where(item => !item.Name.Equals("minecraft", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(item => LoaderInstallService.TryCanonicalizeLoaderName(item.Name, out _) ? 0 : 1)
                    .FirstOrDefault()
                : default;
            var rawLoader = string.IsNullOrEmpty(loader.Name) ? null : loader.Name;
            var loaderName = rawLoader is not null && LoaderInstallService.TryCanonicalizeLoaderName(rawLoader, out var canonical)
                ? canonical
                : rawLoader;
            var loaderVersion = string.IsNullOrEmpty(loader.Name) || loader.Value.ValueKind != JsonValueKind.String ? null : loader.Value.GetString();
            return new ModpackManifest("modrinth", StringProperty(root, "name"), StringProperty(dependencies, "minecraft"),
                loaderName, loaderVersion, ReadModrinthFiles(root));
        }

        var curse = archive.GetEntry("manifest.json");
        if (curse is not null)
        {
            using var document = ReadJson(curse);
            var root = document.RootElement;
            var minecraft = root.TryGetProperty("minecraft", out var game) ? game : default;
            var loader = minecraft.ValueKind == JsonValueKind.Object && minecraft.TryGetProperty("modLoaders", out var loaders) && loaders.ValueKind == JsonValueKind.Array
                ? loaders.EnumerateArray().FirstOrDefault()
                : default;
            var loaderText = loader.ValueKind == JsonValueKind.Object ? StringProperty(loader, "id") : null;
            var separator = loaderText?.IndexOf('-') ?? -1;
            var rawLoader = separator > 0 && loaderText is not null ? loaderText[..separator] : loaderText;
            var loaderName = rawLoader is not null && LoaderInstallService.TryCanonicalizeLoaderName(rawLoader, out var canonical)
                ? canonical
                : rawLoader;
            var loaderVersion = separator > 0 && loaderText is not null ? loaderText[(separator + 1)..] : null;
            return new ModpackManifest("curseforge", StringProperty(root, "name"), StringProperty(minecraft, "version"),
                loaderName, loaderVersion, ReadCurseForgeFiles(root));
        }
        throw new InvalidDataException("整合包缺少 modrinth.index.json 或 manifest.json。");
    }

    private async Task DownloadPackFileAsync(ModpackDownload file, string destination, Action<long, long?, string?>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Exception? last = null;
        foreach (var url in file.Urls)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("整合包文件链接无效或不是 HTTPS。");
            try
            {
                var (expectedHash, expectedAlgorithm) =
                    file.Sha512 is not null ? (file.Sha512, "sha512")
                    : file.Sha1 is not null ? (file.Sha1, "sha1")
                    : file.Md5 is not null ? (file.Md5, "md5")
                    : ((string?)null, "sha1");
                await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
                    expectedHash, file.Size, progress, cancellationToken, expectedHashAlgorithm: expectedAlgorithm);
                return;
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or TaskCanceledException)
            {
                if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
                last = exception;
                TryDeleteFile(destination);
                TryDeleteFile(destination + ".part");
            }
        }
        throw new IOException($"无法下载整合包文件 {file.Path}：{last?.Message}", last);
    }

    private static IReadOnlyList<ModpackDownload> ReadModrinthFiles(JsonElement root)
    {
        if (!root.TryGetProperty("files", out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Modrinth 整合包缺少 files 清单。");
        var result = new List<ModpackDownload>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.TryGetProperty("env", out var env) && env.ValueKind == JsonValueKind.Object
                && string.Equals(StringProperty(env, "client"), "unsupported", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var path = StringProperty(item, "path") ?? throw new InvalidDataException("Modrinth 文件项缺少 path。");
            var urls = item.TryGetProperty("downloads", out var downloads) && downloads.ValueKind == JsonValueKind.Array
                ? downloads.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!).ToArray()
                : [];
            var hashes = item.TryGetProperty("hashes", out var hashObject) ? hashObject : default;
            var sha1 = StringProperty(hashes, "sha1");
            var sha512 = StringProperty(hashes, "sha512");
            if (urls.Length == 0) throw new InvalidDataException($"整合包文件没有下载地址：{path}");
            if (sha1 is null && sha512 is null) throw new InvalidDataException($"整合包文件没有 SHA-1 或 SHA-512 校验值：{path}");
            result.Add(new ModpackDownload(path, urls, sha1, sha512, Int64Property(item, "fileSize")));
        }
        return result;
    }

    private static IReadOnlyList<ModpackDownload> ReadCurseForgeFiles(JsonElement root)
    {
        if (!root.TryGetProperty("files", out var array) || array.ValueKind != JsonValueKind.Array) return [];
        var result = new List<ModpackDownload>();
        foreach (var item in array.EnumerateArray())
        {
            var projectId = (int?)Int64Property(item, "projectID");
            var fileId = (int?)Int64Property(item, "fileID");
            var url = StringProperty(item, "downloadUrl") ?? StringProperty(item, "url");
            if (url is null)
            {
                result.Add(new ModpackDownload($"curseforge/{projectId}/{fileId}", [], null, null, null, null, projectId, fileId));
                continue;
            }
            var sha1 = StringProperty(item, "sha1");
            var sha512 = StringProperty(item, "sha512");
            var md5 = StringProperty(item, "md5");
            if (item.TryGetProperty("hashes", out var hashes) && hashes.ValueKind == JsonValueKind.Array)
            {
                foreach (var hash in hashes.EnumerateArray())
                {
                    var algorithm = Int64Property(hash, "algo");
                    var value = StringProperty(hash, "value");
                    if (value is null) continue;
                    if (algorithm == 1) sha1 ??= value;
                    else if (algorithm == 2) md5 ??= value;
                }
            }
            if (sha1 is null && sha512 is null && md5 is null)
                throw new InvalidDataException("CurseForge 文件缺少受支持的 SHA-1 / SHA-512 / MD5 校验值。");
            var path = StringProperty(item, "path") ?? StringProperty(item, "fileName")
                ?? throw new InvalidDataException("CurseForge 文件缺少路径。");
            result.Add(new ModpackDownload(path, [url], sha1, sha512, Int64Property(item, "fileSize"), md5, projectId, fileId));
        }
        return result;
    }

    private static void ValidateArchive(ZipArchive archive)
    {
        if (archive.Entries.Count > MaximumEntries) throw new InvalidDataException("整合包条目过多。");
        long expandedBytes = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var normalized = entry.FullName.Replace('\\', '/');
            if (normalized.Length > 500 || normalized.StartsWith('/') || normalized.Contains(':') || normalized.Split('/').Any(part => part == ".."))
                throw new InvalidDataException("整合包包含不安全路径。");
            var unixType = (entry.ExternalAttributes >> 16) & 0xF000;
            var dosAttributes = entry.ExternalAttributes & 0xFFFF;
            if (unixType == 0xA000 || (dosAttributes & 0x400) != 0)
                throw new InvalidDataException("整合包包含符号链接或重解析点。");
            if (entry.Length > MaximumEntryBytes) throw new InvalidDataException("整合包单个文件超过 512 MiB。");
            expandedBytes = checked(expandedBytes + entry.Length);
            if (expandedBytes > MaximumExpandedBytes) throw new InvalidDataException("整合包解压后超过 2 GiB。");
            if (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 && entry.Length / Math.Max(1, entry.CompressedLength) > 1000)
                throw new InvalidDataException("整合包压缩率异常，已阻止可能的压缩炸弹。");
            if (entry.Length > 0 && !names.Add(normalized.TrimEnd('/')))
                throw new InvalidDataException("整合包含有重复路径，无法安全安装。");
        }
    }

    private static JsonDocument ReadJson(ZipArchiveEntry entry)
    {
        if (entry.Length <= 0 || entry.Length > MaximumManifestBytes) throw new InvalidDataException("整合包清单为空或超过 4 MiB。");
        using var stream = entry.Open();
        using var buffer = new MemoryStream((int)entry.Length);
        stream.CopyTo(buffer);
        return JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 64 });
    }

    private static async Task ApplyOverridesAsync(string archivePath, string instanceDirectory, string format, CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var prefixes = format.Equals("modrinth", StringComparison.OrdinalIgnoreCase)
            ? new[] { "overrides/", "client-overrides/" }
            : new[] { "overrides/" };
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = entry.FullName.Replace('\\', '/');
            var prefix = prefixes.FirstOrDefault(candidate => path.StartsWith(candidate, StringComparison.OrdinalIgnoreCase));
            if (prefix is null || string.IsNullOrEmpty(entry.Name)) continue;
            var destination = SafePath(instanceDirectory, path[prefix.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using var input = entry.Open();
            await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true);
            await input.CopyToAsync(output, cancellationToken);
        }
    }

    private static string SafePath(string root, string relative)
    {
        var normalized = relative.Replace('\\', '/');
        if (Path.IsPathRooted(normalized) || normalized.Contains(':') || normalized.Split('/').Any(part => part is ".." or "." or ""))
            throw new InvalidDataException("整合包包含不安全路径。");
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(fullRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("整合包路径越界。");
        return path;
    }

    private static void TryDeleteFile(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    private static string? StringProperty(JsonElement root, string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long? Int64Property(JsonElement root, string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.TryGetInt64(out var result) ? result : null;
}
