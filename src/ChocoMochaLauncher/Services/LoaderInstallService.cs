using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services.Java;
using ChocoMochaLauncher.Services.Launch;

namespace ChocoMochaLauncher.Services;

/// <summary>Installs Fabric, Quilt, LiteLoader, Forge, NeoForge, and OptiFine loader profiles and patches on top of Mojang versions.</summary>
public sealed class LoaderInstallService
{
    private readonly VersionCatalog _versions;
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;
    private readonly GameInstallService _games;
    private readonly InstanceCatalog _instances;
    private readonly DownloadQueue _queue;
    private readonly JavaSelector? _javaSelector;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public LoaderInstallService(VersionCatalog versions, DownloadTransport transport, DownloadSettingsStore settings,
        GameInstallService games, InstanceCatalog instances, DownloadQueue queue, JavaSelector? javaSelector = null)
    {
        _versions = versions;
        _transport = transport;
        _settings = settings;
        _games = games;
        _instances = instances;
        _queue = queue;
        _javaSelector = javaSelector;
    }

    public async Task<IReadOnlyList<LoaderVersionEntry>> GetVersionsAsync(string loader, string minecraftVersion, CancellationToken cancellationToken = default)
    {
        if (loader.Equals("Forge", StringComparison.OrdinalIgnoreCase))
            return await GetForgeVersionsAsync(minecraftVersion, cancellationToken);
        if (loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase))
            return await GetNeoForgeVersionsAsync(minecraftVersion, cancellationToken);
        if (loader.Equals("LiteLoader", StringComparison.OrdinalIgnoreCase))
            return await GetLiteLoaderVersionsAsync(minecraftVersion, cancellationToken);
        if (loader.Equals("OptiFine", StringComparison.OrdinalIgnoreCase))
            return await GetOptiFineVersionsAsync(minecraftVersion, cancellationToken);

        var uri = BuildVersionsUri(loader, minecraftVersion);
        var text = await _transport.GetTextAsync(uri, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("加载器版本响应格式无效。");
        var result = new List<LoaderVersionEntry>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("loader", out var loaderNode) || loaderNode.ValueKind != JsonValueKind.Object) continue;
            var version = String(loaderNode, "version");
            if (string.IsNullOrWhiteSpace(version)) continue;
            var stable = loaderNode.TryGetProperty("stable", out var stableNode) && stableNode.ValueKind == JsonValueKind.True;
            result.Add(new LoaderVersionEntry(CanonicalLoader(loader), version, stable, minecraftVersion,
                InstallerUri: BuildProfileUri(loader, minecraftVersion, version).ToString()));
        }
        return result.DistinctBy(item => item.Version, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool TryCanonicalizeLoaderName(string? raw, out string canonical)
    {
        canonical = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        switch (raw.Trim().ToLowerInvariant())
        {
            case "fabric":
            case "fabric-loader":
                canonical = "Fabric";
                return true;
            case "quilt":
            case "quilt-loader":
                canonical = "Quilt";
                return true;
            case "forge":
                canonical = "Forge";
                return true;
            case "neoforge":
                canonical = "NeoForge";
                return true;
            case "liteloader":
                canonical = "LiteLoader";
                return true;
            case "optifine":
                canonical = "OptiFine";
                return true;
            default:
                return false;
        }
    }

    public static string? GetOptiFineCompatibilityError(string minecraftVersion, string? mainLoader)
    {
        if (string.IsNullOrWhiteSpace(mainLoader)) return null;
        if (mainLoader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase))
            return "OptiFine 与 NeoForge 不兼容。";
        if (mainLoader.Equals("Forge", StringComparison.OrdinalIgnoreCase)
            && HmclGameVersion.Compare(minecraftVersion, "1.13") >= 0
            && HmclGameVersion.Compare(minecraftVersion, "1.14.4") < 0)
            return "OptiFine 不支持 Forge 1.13–1.14.3。";
        if ((mainLoader.Equals("Fabric", StringComparison.OrdinalIgnoreCase) || mainLoader.Equals("Quilt", StringComparison.OrdinalIgnoreCase))
            && HmclGameVersion.Compare(minecraftVersion, "1.20.5") >= 0)
            return $"OptiFine 不兼容 {mainLoader} 1.20.5+。";
        return null;
    }

    public async Task<LoaderVersionEntry> ResolveLoaderVersionAsync(
        string rawLoader,
        string minecraftVersion,
        string? requestedVersion,
        CancellationToken cancellationToken = default)
    {
        if (!TryCanonicalizeLoaderName(rawLoader, out var loader))
            throw new NotSupportedException($"暂不支持加载器：{rawLoader}。");

        var trimmed = string.IsNullOrWhiteSpace(requestedVersion) ? null : requestedVersion.Trim();
        if (loader.Equals("Forge", StringComparison.OrdinalIgnoreCase)
            && trimmed is not null
            && trimmed.StartsWith(minecraftVersion + "-", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[(minecraftVersion.Length + 1)..];
        }

        IReadOnlyList<LoaderVersionEntry> catalogVersions = [];
        Exception? catalogError = null;
        try
        {
            catalogVersions = await GetVersionsAsync(loader, minecraftVersion, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or JsonException or InvalidDataException)
        {
            catalogError = exception;
        }

        if (trimmed is null)
        {
            if (catalogVersions.Count == 0)
                throw catalogError ?? new InvalidDataException($"没有找到 {minecraftVersion} 的可用 {loader} 版本。");
            var ordered = catalogVersions.OrderByDescending(item => item.Version, NaturalVersionComparer.Instance).ToArray();
            return ordered.FirstOrDefault(item => item.Recommended || item.Stable) ?? ordered[0];
        }

        var match = catalogVersions.FirstOrDefault(item =>
            string.Equals(item.Version, trimmed, StringComparison.OrdinalIgnoreCase)
            || (loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Version, $"{minecraftVersion}-{trimmed}", StringComparison.OrdinalIgnoreCase)));
        if (match is not null) return match;

        if (loader.Equals("Fabric", StringComparison.OrdinalIgnoreCase) || loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase))
            return new LoaderVersionEntry(loader, trimmed, true, minecraftVersion,
                InstallerUri: BuildProfileUri(loader, minecraftVersion, trimmed).ToString());
        if (loader.Equals("Forge", StringComparison.OrdinalIgnoreCase))
        {
            var full = $"{minecraftVersion}-{trimmed}";
            return new LoaderVersionEntry("Forge", trimmed, true, minecraftVersion,
                InstallerUri: new Uri(new Uri("https://maven.minecraftforge.net/net/minecraftforge/forge/"), $"{full}/forge-{full}-installer.jar").ToString());
        }
        if (loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase))
        {
            var ver = minecraftVersion.Equals("1.20.1", StringComparison.OrdinalIgnoreCase) && !trimmed.StartsWith("1.20.1-", StringComparison.OrdinalIgnoreCase)
                ? $"1.20.1-{trimmed}"
                : trimmed;
            return new LoaderVersionEntry("NeoForge", ver, true, minecraftVersion,
                InstallerUri: NeoForgeInstallerUri(minecraftVersion, ver));
        }

        throw catalogError ?? new InvalidDataException($"找不到 {minecraftVersion} 的 {loader} {trimmed} 版本。");
    }

    public Guid EnqueueInstall(string gameRoot, MinecraftVersionEntry minecraft, LoaderVersionEntry loader, string? instanceName = null, LoaderVersionEntry? optiFine = null)
    {
        var name = GameInstallService.NormalizeInstanceName(string.IsNullOrWhiteSpace(instanceName) ? $"{minecraft.Id} {loader.Loader}" : instanceName);
        var title = optiFine is null
            ? $"安装 {minecraft.Id} · {loader.Loader} {loader.Version}"
            : $"安装 {minecraft.Id} · {loader.Loader} + OptiFine {optiFine.Version}";
        return _queue.Enqueue(title, async context =>
        {
            context.SetState(DownloadTaskState.Resolving);
            await InstallAsync(new LoaderInstallRequest(gameRoot, minecraft, loader, name, optiFine), context.Report, context.CancellationToken);
        });
    }

    public async Task<InstallResult> InstallAsync(
        LoaderInstallRequest request,
        Action<long, long?, string?>? progress = null,
        CancellationToken cancellationToken = default,
        Func<string, CancellationToken, Task>? populateDraft = null)
    {
        if (request.OptiFine is not null)
        {
            var compatError = GetOptiFineCompatibilityError(request.Minecraft.Id, request.Loader.Loader);
            if (compatError is not null) throw new InvalidOperationException(compatError);
        }
        if (!request.Loader.Loader.Equals("Fabric", StringComparison.OrdinalIgnoreCase) && !request.Loader.Loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase))
            return await InstallNonFabricAsync(request, progress, cancellationToken, populateDraft);
        var root = Path.GetFullPath(request.GameRoot);
        Directory.CreateDirectory(root);
        var name = GameInstallService.NormalizeInstanceName(request.InstanceName);
        var finalVersion = Path.Combine(root, "versions", name);
        if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var baseDirectory = Path.Combine(root, "versions", request.Minecraft.Id);
            if (!File.Exists(Path.Combine(baseDirectory, request.Minecraft.Id + ".json")))
            {
                progress?.Invoke(0, null, "准备基础版本");
                await _games.InstallAsync(new GameInstallRequest(root, request.Minecraft, request.Minecraft.Id), progress, cancellationToken);
            }

            var profileUri = BuildProfileUri(request.Loader.Loader, request.Minecraft.Id, request.Loader.Version);
            var profileBytes = await _transport.GetBytesAsync(profileUri, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
            using var profileDocument = JsonDocument.Parse(profileBytes, new JsonDocumentOptions { MaxDepth = 64 });
            if (profileDocument.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("加载器安装清单格式无效。");
            var profile = JsonNode.Parse(profileBytes)?.AsObject() ?? throw new InvalidDataException("加载器安装清单为空。");
            profile["id"] = name;
            profile["inheritsFrom"] = request.Minecraft.Id;
            var libraries = ReadLibraries(profileDocument.RootElement);
            var total = libraries.Sum(item => item.Size ?? 0);
            long completed = 0;
            var draftId = Guid.NewGuid().ToString("N");
            var draftRoot = Path.Combine(root, ".choco", "drafts", draftId);
            var draftVersion = Path.Combine(draftRoot, "versions", name);
            var workRoot = Path.Combine(draftRoot, "work");
            Directory.CreateDirectory(draftVersion);
            Directory.CreateDirectory(workRoot);
            try
            {
                var librariesRoot = Path.Combine(root, "libraries");
                var distinctLibraries = libraries
                    .Select(library => (Library: library, Target: SafeCombine(librariesRoot, library.Path)))
                    .GroupBy(item => item.Target, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToArray();
                if (distinctLibraries.Length > 0)
                {
                    using var libGate = new SemaphoreSlim(4, 4);
                    var libTasks = distinctLibraries.Select(async item =>
                    {
                        await libGate.WaitAsync(cancellationToken);
                        try
                        {
                            long lastFile = 0;
                            object fileLock = new();
                            await _transport.DownloadFileAsync(item.Library.Url, DownloadCategory.Files, _settings.Current.FileSource,
                                item.Target, item.Library.Hash, item.Library.Size,
                                (received, _, source) =>
                                {
                                    long delta;
                                    lock (fileLock)
                                    {
                                        if (received <= lastFile) return;
                                        delta = received - lastFile;
                                        lastFile = received;
                                    }
                                    var sum = Interlocked.Add(ref completed, delta);
                                    progress?.Invoke(sum, total > 0 ? total : null, source);
                                },
                                cancellationToken,
                                expectedHashAlgorithm: item.Library.HashAlgorithm);
                        }
                        finally { libGate.Release(); }
                    }).ToArray();
                    await Task.WhenAll(libTasks);
                }

                string? optiFineCoordinateVersion = null;
                if (request.OptiFine is not null)
                {
                    optiFineCoordinateVersion = await ApplyOptiFineAsync(
                        profile, request.Minecraft, request.OptiFine, request.Loader.Loader, root, workRoot, progress, cancellationToken);
                }

                await File.WriteAllTextAsync(Path.Combine(draftVersion, name + ".json"), profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
                var metadataDirectory = Path.Combine(draftVersion, ".choco");
                Directory.CreateDirectory(metadataDirectory);
                await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "install.json"), JsonSerializer.Serialize(new
                {
                    schemaVersion = 1,
                    kind = "loader",
                    status = "completed",
                    loader = request.Loader.Loader,
                    loaderVersion = request.Loader.Version,
                    optiFineVersion = optiFineCoordinateVersion,
                    versionId = request.Minecraft.Id,
                    instanceName = name,
                    installedAt = DateTimeOffset.UtcNow
                }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

                if (populateDraft is not null)
                    await populateDraft(draftVersion, cancellationToken);

                Directory.CreateDirectory(Path.Combine(root, "versions"));
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
                Directory.Move(draftVersion, finalVersion);
                var refreshed = await _instances.RefreshAsync(CancellationToken.None);
                var installed = refreshed.FirstOrDefault(instance => string.Equals(instance.Path, finalVersion, StringComparison.OrdinalIgnoreCase));
                if (installed is not null) await _instances.SetIconAsync(installed, request.Loader.Loader.ToLowerInvariant(), CancellationToken.None);
                return new InstallResult(request.Minecraft.Id, finalVersion, false);
            }
            catch
            {
                TryDeleteDirectory(draftRoot);
                throw;
            }
            finally { TryDeleteDirectory(draftRoot); }
        }
        finally { _gate.Release(); }
    }

    private static ZipArchive OpenInstallerArchive(string path)
    {
        try
        {
            return ZipFile.OpenRead(path);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException("加载器安装器不是有效的 ZIP/JAR 文件。", exception);
        }
    }

    private static JsonObject ParseJsonObject(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 128 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"安装器清单不是 JSON 对象：{entry.FullName}");
        return JsonNode.Parse(document.RootElement.GetRawText())?.AsObject()
            ?? throw new InvalidDataException($"安装器清单为空：{entry.FullName}");
    }

    private static ZipArchiveEntry? FindArchiveEntry(ZipArchive archive, string path)
    {
        var normalized = path.Replace('\\', '/').TrimStart('/');
        return archive.Entries.FirstOrDefault(entry =>
            entry.FullName.Replace('\\', '/').TrimStart('/').Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static string? String(JsonObject? objectNode, string name) =>
        objectNode?[name] is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;

    private static long? Long(JsonObject? objectNode, string name) =>
        objectNode?[name] is JsonValue value && value.TryGetValue<long>(out var result) ? result : null;

    private static string LoaderMavenRoot(string loader) =>
        loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase)
            ? "https://maven.neoforged.net/releases/"
            : "https://maven.minecraftforge.net/";

    private static string SafeFilePart(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value is "." or ".." || value.Contains("..", StringComparison.Ordinal))
            throw new InvalidDataException("安装器版本路径无效。");
        var invalid = Path.GetInvalidFileNameChars();
        var result = new string(value.Where(character => !invalid.Contains(character) && character != '/' && character != '\\').ToArray());
        if (string.IsNullOrWhiteSpace(result)) throw new InvalidDataException("安装器版本路径无效。");
        return result;
    }

    private static void ValidateLoaderVersionJson(JsonObject versionJson, string loader, string minecraftVersion)
    {
        if (String(versionJson, "mainClass") is not { Length: > 0 })
            throw new InvalidDataException($"{loader} 版本清单缺少 mainClass。");
        if (versionJson["libraries"] is not JsonArray libraries || libraries.Count == 0)
            throw new InvalidDataException($"{loader} 版本清单缺少 libraries。");
        var text = versionJson.ToJsonString();
        if (!text.Contains(loader, StringComparison.OrdinalIgnoreCase)
            && !text.Contains("fml", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("forge", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{loader} 版本清单未包含加载器启动参数。");
        _ = minecraftVersion;
    }

    private static string ReadJarMainClass(string jarPath)
    {
        using var archive = ZipFile.OpenRead(jarPath);
        var entry = archive.GetEntry("META-INF/MANIFEST.MF")
            ?? throw new InvalidDataException($"处理器 JAR 缺少 MANIFEST.MF：{jarPath}");
        using var reader = new StreamReader(entry.Open());
        while (reader.ReadLine() is { } line)
            if (line.StartsWith("Main-Class:", StringComparison.OrdinalIgnoreCase))
                return line["Main-Class:".Length..].Trim();
        return string.Empty;
    }

    private static void TryKill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static string TrimProcessOutput(string error, string output)
    {
        var text = string.Join(Environment.NewLine, new[] { error, output }.Where(value => !string.IsNullOrWhiteSpace(value)));
        return text.Length <= 1200 ? text : text[..1200];
    }

    private static string Sha1File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    private static void VerifyArtifactFile(string path, string coordinate, string? sha1, long? size)
    {
        var info = new FileInfo(path);
        if (size is not null && info.Length != size.Value)
            throw new InvalidDataException($"加载器库大小校验失败：{coordinate}（{info.Length} / {size} 字节）。");
        if (string.IsNullOrWhiteSpace(sha1)) return;
        if (sha1.Length != 40 || !sha1.All(Uri.IsHexDigit))
            throw new InvalidDataException($"加载器库 SHA-1 格式无效：{coordinate}");
        if (!Sha1File(path).Equals(sha1, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"加载器库 SHA-1 校验失败：{coordinate}");
    }

    private static string EnsureUnderRoot(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(root, path));
        if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("处理器输出路径越界。");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private Uri BuildVersionsUri(string loader, string minecraftVersion)
    {
        var encodedGame = Uri.EscapeDataString(minecraftVersion);
        return loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase)
            ? new Uri(DownloadEndpoints.QuiltMeta, $"versions/loader/{encodedGame}")
            : new Uri(DownloadEndpoints.FabricMeta, $"versions/loader/{encodedGame}");
    }

    private async Task<IReadOnlyList<LoaderVersionEntry>> GetForgeVersionsAsync(string minecraftVersion, CancellationToken cancellationToken)
    {
        var text = await _transport.GetTextAsync(DownloadEndpoints.ForgeMaven, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
        var document = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
        var versions = document.Descendants().Where(node => node.Name.LocalName == "version").Select(node => node.Value.Trim())
            .Where(version => version.StartsWith(minecraftVersion + "-", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var promotions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var promotionText = await _transport.GetTextAsync(DownloadEndpoints.ForgePromotions, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
            using var promotionDocument = JsonDocument.Parse(promotionText);
            if (promotionDocument.RootElement.TryGetProperty("promos", out var promos) && promos.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in new[] { minecraftVersion + "-recommended", minecraftVersion + "-latest" })
                    if (promos.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                        promotions.Add(minecraftVersion + "-" + value.GetString());
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or HttpRequestException) { }
        return versions.Select(version => new LoaderVersionEntry("Forge", version[(minecraftVersion.Length + 1)..],
            promotions.Contains(version), minecraftVersion, Recommended: promotions.Contains(version),
            InstallerUri: new Uri(new Uri("https://maven.minecraftforge.net/net/minecraftforge/forge/"), $"{version}/forge-{version}-installer.jar").ToString())).ToArray();
    }

    private async Task<IReadOnlyList<LoaderVersionEntry>> GetNeoForgeVersionsAsync(string minecraftVersion, CancellationToken cancellationToken)
    {
        var endpoint = minecraftVersion.Equals("1.20.1", StringComparison.OrdinalIgnoreCase)
            ? DownloadEndpoints.NeoForgeLegacyVersions : DownloadEndpoints.NeoForgeVersions;
        var text = await _transport.GetTextAsync(endpoint, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
        using var document = JsonDocument.Parse(text);
        var values = ReadVersionStrings(document.RootElement);
        return values.Where(version => NeoForgeMatchesMinecraft(version, minecraftVersion))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(version => new LoaderVersionEntry("NeoForge", version, true, minecraftVersion,
                InstallerUri: NeoForgeInstallerUri(minecraftVersion, version))).ToArray();
    }

    private static string NeoForgeInstallerUri(string minecraftVersion, string version)
    {
        if (minecraftVersion.Equals("1.20.1", StringComparison.OrdinalIgnoreCase)
            || version.StartsWith(minecraftVersion + "-", StringComparison.OrdinalIgnoreCase))
            return new Uri(new Uri("https://maven.neoforged.net/releases/net/neoforged/forge/"),
                $"{version}/forge-{version}-installer.jar").ToString();
        return new Uri(new Uri("https://maven.neoforged.net/releases/net/neoforged/neoforge/"),
            $"{version}/neoforge-{version}-installer.jar").ToString();
    }

    private async Task<IReadOnlyList<LoaderVersionEntry>> GetLiteLoaderVersionsAsync(string minecraftVersion, CancellationToken cancellationToken)
    {
        var text = await _transport.GetTextAsync(DownloadEndpoints.LiteLoaderVersions, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
        using var document = JsonDocument.Parse(text);
        var result = new List<LoaderVersionEntry>();
        foreach (var item in EnumerateObjects(document.RootElement))
        {
            var game = String(item, "mcversion") ?? String(item, "gameVersion") ?? String(item, "mcVersion");
            var version = String(item, "version") ?? String(item, "latest");
            if (!string.Equals(game, minecraftVersion, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(version)) continue;
            var url = String(item, "url") ?? String(item, "download");
            result.Add(new LoaderVersionEntry("LiteLoader", version, !Bool(item, "snapshot"), minecraftVersion, InstallerUri: url));
        }
        return result.DistinctBy(item => item.Version, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<IReadOnlyList<LoaderVersionEntry>> GetOptiFineVersionsAsync(string minecraftVersion, CancellationToken cancellationToken)
    {
        var uri = new Uri(DownloadEndpoints.OptiFineVersions, Uri.EscapeDataString(minecraftVersion));
        var text = await _transport.GetTextAsync(uri, DownloadCategory.VersionMetadata, _settings.Current.VersionSource, cancellationToken);
        using var document = JsonDocument.Parse(text);
        var result = new List<LoaderVersionEntry>();
        foreach (var item in document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray() : [])
        {
            var type = String(item, "type") ?? "HD_U";
            var patch = String(item, "patch") ?? String(item, "version");
            if (string.IsNullOrWhiteSpace(patch)) continue;
            var display = $"{type} {patch}";
            var url = new Uri(DownloadEndpoints.OptiFineVersions, $"{Uri.EscapeDataString(minecraftVersion)}/{Uri.EscapeDataString(type)}/{Uri.EscapeDataString(patch)}").ToString();
            result.Add(new LoaderVersionEntry("OptiFine", display, !patch.StartsWith("pre", StringComparison.OrdinalIgnoreCase) && !patch.StartsWith("alpha", StringComparison.OrdinalIgnoreCase), minecraftVersion, InstallerUri: url));
        }
        return result.DistinctBy(item => item.Version, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<InstallResult> InstallNonFabricAsync(
        LoaderInstallRequest request,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken,
        Func<string, CancellationToken, Task>? populateDraft)
    {
        var loader = request.Loader.Loader;
        if (loader.Equals("OptiFine", StringComparison.OrdinalIgnoreCase))
            return await InstallOptiFineStandaloneAsync(request, progress, cancellationToken, populateDraft);
        if (loader.Equals("LiteLoader", StringComparison.OrdinalIgnoreCase))
            return await InstallLiteLoaderAsync(request, progress, cancellationToken, populateDraft);
        if (loader.Equals("Forge", StringComparison.OrdinalIgnoreCase)
            || loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase))
            return await InstallForgeLikeAsync(request, progress, cancellationToken, populateDraft);
        throw new InvalidOperationException($"暂不支持加载器：{loader}。");
    }

    /// <summary>
    /// Installs Forge and NeoForge using the same installer/profile/processor model
    /// used by HMCL. The installer is treated as an archive, never as an opaque
    /// executable: profile libraries are materialized first, client processors run
    /// in declaration order, and every declared output is SHA-1 verified before commit.
    /// </summary>
    private async Task<InstallResult> InstallForgeLikeAsync(LoaderInstallRequest request,
        Action<long, long?, string?>? progress, CancellationToken cancellationToken,
        Func<string, CancellationToken, Task>? populateDraft)
    {
        var root = Path.GetFullPath(request.GameRoot);
        var name = GameInstallService.NormalizeInstanceName(request.InstanceName);
        var finalVersion = Path.Combine(root, "versions", name);
        if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
        if (!Uri.TryCreate(request.Loader.InstallerUri, UriKind.Absolute, out var installerUri)
            || installerUri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException($"{request.Loader.Loader} 安装器地址无效或不是 HTTPS。");

        await _gate.WaitAsync(cancellationToken);
        var draftId = Guid.NewGuid().ToString("N");
        var draftRoot = Path.Combine(root, ".choco", "drafts", draftId);
        var workRoot = Path.Combine(draftRoot, "work");
        var draftVersion = Path.Combine(draftRoot, "versions", name);
        var committed = false;
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(workRoot);
            Directory.CreateDirectory(draftVersion);
            var baseDirectory = Path.Combine(root, "versions", request.Minecraft.Id);
            if (!File.Exists(Path.Combine(baseDirectory, request.Minecraft.Id + ".json")))
            {
                progress?.Invoke(0, null, "准备基础版本");
                await _games.InstallAsync(new GameInstallRequest(root, request.Minecraft, request.Minecraft.Id), progress, cancellationToken);
            }

            var installerDirectory = Path.Combine(root, ".choco", "installers", request.Loader.Loader.ToLowerInvariant(),
                SafeFilePart(request.Loader.Version));
            var installerPath = Path.Combine(installerDirectory, "installer.jar");
            Directory.CreateDirectory(installerDirectory);
            progress?.Invoke(0, null, $"下载 {request.Loader.Loader} 安装器");
            await _transport.DownloadFileAsync(installerUri, DownloadCategory.Files, _settings.Current.FileSource,
                installerPath, null, null, progress, cancellationToken);

            using var archive = OpenInstallerArchive(installerPath);
            var profileEntry = archive.GetEntry("install_profile.json")
                ?? throw new InvalidDataException($"{request.Loader.Loader} 安装器缺少 install_profile.json。");
            var profile = ParseJsonObject(profileEntry);
            var modern = profile.TryGetPropertyValue("spec", out _)
                || profile.TryGetPropertyValue("processors", out _);
            JsonObject versionJson;
            if (modern)
                versionJson = await InstallModernForgeProfileAsync(archive, profile, request, root, workRoot, progress, cancellationToken);
            else
                versionJson = await InstallLegacyForgeProfileAsync(archive, profile, request, root, progress, cancellationToken);

            versionJson["id"] = name;
            versionJson["inheritsFrom"] = request.Minecraft.Id;
            ValidateLoaderVersionJson(versionJson, request.Loader.Loader, request.Minecraft.Id);

            string? optiFineCoordinateVersion = null;
            if (request.OptiFine is not null)
            {
                optiFineCoordinateVersion = await ApplyOptiFineAsync(
                    versionJson, request.Minecraft, request.OptiFine, request.Loader.Loader, root, workRoot, progress, cancellationToken);
            }

            await File.WriteAllTextAsync(Path.Combine(draftVersion, name + ".json"),
                versionJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            var metadataDirectory = Path.Combine(draftVersion, ".choco");
            Directory.CreateDirectory(metadataDirectory);
            await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "install.json"),
                JsonSerializer.Serialize(new
                {
                    schemaVersion = 1,
                    kind = "loader",
                    status = "completed",
                    loader = request.Loader.Loader,
                    loaderVersion = request.Loader.Version,
                    optiFineVersion = optiFineCoordinateVersion,
                    minecraftVersion = request.Minecraft.Id,
                    instanceName = name,
                    installedAt = DateTimeOffset.UtcNow
                }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

            if (populateDraft is not null)
                await populateDraft(draftVersion, cancellationToken);

            Directory.CreateDirectory(Path.Combine(root, "versions"));
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
            Directory.Move(draftVersion, finalVersion);
            committed = true;
            var refreshed = await _instances.RefreshAsync(CancellationToken.None);
            var installed = refreshed.FirstOrDefault(instance => string.Equals(instance.Path, finalVersion, StringComparison.OrdinalIgnoreCase));
            if (installed is not null) await _instances.SetIconAsync(installed, request.Loader.Loader.ToLowerInvariant(), CancellationToken.None);
            return new InstallResult(request.Minecraft.Id, finalVersion, false);
        }
        catch
        {
            if (!committed) TryDeleteDirectory(draftRoot);
            throw;
        }
        finally
        {
            _gate.Release();
            TryDeleteDirectory(draftRoot);
        }
    }

    private async Task<JsonObject> InstallModernForgeProfileAsync(
        ZipArchive archive,
        JsonObject profile,
        LoaderInstallRequest request,
        string root,
        string workRoot,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken)
    {
        var minecraft = String(profile, "minecraft") ?? request.Minecraft.Id;
        if (!string.Equals(minecraft, request.Minecraft.Id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"安装器目标 Minecraft {minecraft} 与所选版本 {request.Minecraft.Id} 不一致。");

        var versionPath = String(profile, "json") ?? "version.json";
        var versionEntry = FindArchiveEntry(archive, versionPath)
            ?? throw new InvalidDataException($"安装器缺少版本清单：{versionPath}。");
        var versionJson = ParseJsonObject(versionEntry);
        var installerPath = Path.Combine(root, ".choco", "installers", request.Loader.Loader.ToLowerInvariant(),
            SafeFilePart(request.Loader.Version), "installer.jar");
        var librariesRoot = Path.Combine(root, "libraries");

        var profileLibraries = profile["libraries"] as JsonArray;
        if (profileLibraries is not null)
            await DownloadProfileLibrariesAsync(profileLibraries, archive, root, librariesRoot, request.Loader.Loader,
                progress, cancellationToken);
        var versionLibraries = versionJson["libraries"] as JsonArray;
        if (versionLibraries is not null)
            await DownloadProfileLibrariesAsync(versionLibraries, archive, root, librariesRoot, request.Loader.Loader,
                progress, cancellationToken);
        var processorArtifactHashes = ReadProcessorArtifactHashes(profileLibraries, versionLibraries);

        var mainPath = String(profile, "path");
        if (!string.IsNullOrWhiteSpace(mainPath))
            await MaterializeArtifactAsync(mainPath.Trim('[', ']'), archive, root, librariesRoot, request.Loader.Loader, null, null, cancellationToken);

        var sourceMinecraftJarCheck = Path.Combine(root, "versions", request.Minecraft.Id, request.Minecraft.Id + ".jar");
        if (!File.Exists(sourceMinecraftJarCheck)) throw new FileNotFoundException("基础 Minecraft client JAR 不存在。", sourceMinecraftJarCheck);

        var variables = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SIDE"] = "client",
            ["MINECRAFT_VERSION"] = request.Minecraft.Id,
            ["ROOT"] = Path.GetFullPath(root),
            ["INSTALLER"] = Path.GetFullPath(installerPath),
            ["LIBRARY_DIR"] = Path.GetFullPath(librariesRoot),
            ["MINECRAFT_JAR"] = Path.GetFullPath(sourceMinecraftJarCheck)
        };
        if (profile["data"] is JsonObject data)
        {
            foreach (var pair in data)
            {
                var value = pair.Value is JsonObject objectValue ? String(objectValue, "client") : pair.Value?.GetValue<string>();
                if (value is null) continue;
                variables[pair.Key] = await ResolveDataValueAsync(value, variables, archive, root, workRoot,
                    librariesRoot, request.Loader.Loader, cancellationToken);
            }
        }

        if (profile["processors"] is JsonArray processors)
        {
            var processorIndex = 0;
            foreach (var node in processors.OfType<JsonObject>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (node["sides"] is JsonArray sides && sides.Count > 0
                    && !sides.Any(side => string.Equals(side?.GetValue<string>(), "client", StringComparison.OrdinalIgnoreCase)))
                    continue;
                await RunProcessorAsync(node, variables, archive, root, workRoot, librariesRoot,
                    request.Loader.Loader, request.Minecraft, processorArtifactHashes, processorIndex++, progress, cancellationToken);
            }
        }

        return versionJson;
    }

    private async Task<JsonObject> InstallLegacyForgeProfileAsync(
        ZipArchive archive,
        JsonObject profile,
        LoaderInstallRequest request,
        string root,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken)
    {
        if (profile["install"] is not JsonObject install || profile["versionInfo"] is not JsonObject versionInfo)
            throw new InvalidDataException("旧版 Forge / NeoForge 安装器缺少 install 或 versionInfo。");
        var minecraft = String(install, "minecraft") ?? request.Minecraft.Id;
        if (!string.Equals(minecraft, request.Minecraft.Id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"安装器目标 Minecraft {minecraft} 与所选版本 {request.Minecraft.Id} 不一致。");
        var filePath = String(install, "filePath")
            ?? throw new InvalidDataException("旧版安装器缺少 universal jar 路径。");
        var coordinate = String(install, "path")
            ?? throw new InvalidDataException("旧版安装器缺少 universal jar 坐标。");
        var entry = FindArchiveEntry(archive, filePath)
            ?? throw new InvalidDataException($"旧版安装器缺少 universal jar：{filePath}。");
        var relative = MavenPath(coordinate);
        var destination = SafeCombine(Path.Combine(root, "libraries"), relative);
        await using (var input = entry.Open())
        await using (var output = new FileStream(destination + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
        {
            await input.CopyToAsync(output, cancellationToken);
            await output.FlushAsync(cancellationToken);
        }
        File.Move(destination + ".tmp", destination, true);
        progress?.Invoke(new FileInfo(destination).Length, null, "Forge 安装器内置库");

        // Legacy profiles carry the complete versionInfo object instead of a
        // separate version.json.  Materialize every declared library before
        // committing the profile so the resulting instance is runnable even
        // when the installer only embeds the universal Forge jar.
        if (versionInfo["libraries"] is JsonArray libraries)
        {
            await DownloadProfileLibrariesAsync(libraries, archive, root, Path.Combine(root, "libraries"),
                request.Loader.Loader, progress, cancellationToken);
        }
        return versionInfo;
    }

    private async Task DownloadProfileLibrariesAsync(
        JsonArray libraries,
        ZipArchive archive,
        string root,
        string librariesRoot,
        string loader,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken)
    {
        var pendingDownloads = new List<(string Coordinate, string Destination, Uri Uri, string? Hash, long? Size)>();
        var seenDestinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in libraries.OfType<JsonObject>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var coordinate = String(node, "name");
            if (string.IsNullOrWhiteSpace(coordinate)) continue;
            var downloads = node["downloads"] as JsonObject;
            var artifact = downloads?["artifact"] as JsonObject;
            var url = String(artifact, "url");
            var path = String(artifact, "path") ?? MavenPath(coordinate);
            var hash = String(artifact, "sha1") ?? String(node, "sha1");
            var size = Long(artifact, "size") ?? Long(node, "size");
            var rootUrl = String(node, "url") ?? LoaderMavenRoot(loader);
            Uri? uri = null;
            if (!string.IsNullOrWhiteSpace(url))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException($"加载器库地址无效：{coordinate}");
            }
            else if (Uri.TryCreate(rootUrl, UriKind.Absolute, out var baseUri) && baseUri.Scheme == Uri.UriSchemeHttps)
            {
                uri = new Uri(baseUri, path.Replace('\\', '/'));
            }

            var destination = SafeCombine(librariesRoot, path);
            if (!seenDestinations.Add(destination)) continue;

            // Extract embedded entries & check local cache sequentially so ZipArchive stays single-threaded.
            var embedded = FindArchiveEntry(archive, "maven/" + path);
            if (embedded is not null)
            {
                var temporary = destination + ".tmp";
                try
                {
                    await using (var input = embedded.Open())
                    await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                    {
                        await input.CopyToAsync(output, cancellationToken);
                        await output.FlushAsync(cancellationToken);
                    }
                    VerifyArtifactFile(temporary, coordinate, hash, size);
                    File.Move(temporary, destination, true);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                progress?.Invoke(new FileInfo(destination).Length, size, "安装器内置库");
                continue;
            }

            if (File.Exists(destination))
            {
                var info = new FileInfo(destination);
                try
                {
                    VerifyArtifactFile(destination, coordinate, hash, size);
                    progress?.Invoke(info.Length, size, "缓存");
                    continue;
                }
                catch (InvalidDataException) { }
            }

            if (uri is null) throw new InvalidDataException($"加载器库缺少下载地址：{coordinate}");
            pendingDownloads.Add((coordinate, destination, uri, hash, size));
        }

        if (pendingDownloads.Count == 0) return;

        using var sem = new SemaphoreSlim(4, 4);
        var tasks = pendingDownloads.Select(async item =>
        {
            await sem.WaitAsync(cancellationToken);
            try
            {
                await _transport.DownloadFileAsync(item.Uri, DownloadCategory.Files, _settings.Current.FileSource,
                    item.Destination, item.Hash, item.Size, progress, cancellationToken);
            }
            finally { sem.Release(); }
        }).ToArray();
        await Task.WhenAll(tasks);
    }

    private async Task RunProcessorAsync(
        JsonObject processor,
        Dictionary<string, string> variables,
        ZipArchive archive,
        string root,
        string workRoot,
        string librariesRoot,
        string loader,
        MinecraftVersionEntry minecraft,
        IReadOnlyDictionary<string, string> processorArtifactHashes,
        int index,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken)
    {
        var jarSpec = String(processor, "jar")
            ?? throw new InvalidDataException("处理器缺少 jar。");
        var jarPath = await ResolveProcessorValueAsync(jarSpec, variables, archive, root, workRoot, librariesRoot, loader, cancellationToken);
        VerifyProcessorArtifact(jarSpec, jarPath, processorArtifactHashes);
        var classpath = new List<string>();
        if (processor["classpath"] is JsonArray classpathArray)
            foreach (var item in classpathArray)
                if (item is not null)
                {
                    var artifactSpec = item.GetValue<string>();
                    var artifactPath = await ResolveProcessorValueAsync(artifactSpec, variables, archive, root, workRoot, librariesRoot, loader, cancellationToken);
                    VerifyProcessorArtifact(artifactSpec, artifactPath, processorArtifactHashes);
                    classpath.Add(artifactPath);
                }
        classpath.Add(jarPath);
        var mainClass = ReadJarMainClass(jarPath);
        if (string.IsNullOrWhiteSpace(mainClass)) throw new InvalidDataException($"处理器 JAR 缺少 Main-Class：{jarSpec}");

        var arguments = new List<string>();
        if (processor["args"] is JsonArray args)
            foreach (var item in args)
                if (item is not null)
                    arguments.Add(await ResolveProcessorValueAsync(item.GetValue<string>(), variables, archive, root, workRoot, librariesRoot, loader, cancellationToken));

        var options = ParseProcessorOptions(arguments);
        if (string.Equals(options.GetValueOrDefault("task"), "DOWNLOAD_MOJMAPS", StringComparison.Ordinal)
            && string.Equals(options.GetValueOrDefault("side"), "client", StringComparison.OrdinalIgnoreCase))
        {
            var version = options.GetValueOrDefault("version") ?? throw new InvalidDataException("DOWNLOAD_MOJMAPS 缺少 version。");
            var outputPath = options.GetValueOrDefault("output") ?? throw new InvalidDataException("DOWNLOAD_MOJMAPS 缺少 output。");
            await DownloadMojangMappingsAsync(version, outputPath, minecraft, librariesRoot, cancellationToken);
            progress?.Invoke(index + 1, null, $"完成处理器 {index + 1}");
            return;
        }

        var outputFiles = new List<(string Path, string Hash)>();
        if (processor["outputs"] is JsonObject outputs)
        {
            foreach (var pair in outputs)
            {
                var path = await ResolveProcessorValueAsync(pair.Key, variables, archive, root, workRoot, librariesRoot, loader, cancellationToken);
                var hash = await ResolveProcessorValueAsync(pair.Value?.GetValue<string>() ?? string.Empty, variables, archive, root, workRoot, librariesRoot, loader, cancellationToken);
                if (hash.Length != 40 || !hash.All(Uri.IsHexDigit)) throw new InvalidDataException($"处理器输出校验值无效：{pair.Key}");
                outputFiles.Add((EnsureUnderRoot(librariesRoot, path), hash));
            }
            if (outputFiles.Count > 0 && outputFiles.All(item => File.Exists(item.Path) && Sha1File(item.Path).Equals(item.Hash, StringComparison.OrdinalIgnoreCase)))
            {
                progress?.Invoke(index, null, $"跳过已完成处理器 {index + 1}");
                return;
            }
        }

        progress?.Invoke(index, null, $"正在运行 {loader} 处理器 {index + 1}");
        var java = await SelectProcessorJavaAsync(minecraft.Id, loader, cancellationToken);
        await RunJavaProcessAsync(
            java,
            workRoot,
            string.Join(Path.PathSeparator, classpath),
            mainClass,
            arguments,
            $"{loader} 处理器 {index + 1}",
            cancellationToken);
        foreach (var item in outputFiles)
        {
            if (!File.Exists(item.Path)) throw new InvalidDataException($"处理器未生成输出文件：{item.Path}");
            var actual = Sha1File(item.Path);
            if (!actual.Equals(item.Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"处理器输出校验失败：{item.Path}");
        }
        progress?.Invoke(index + 1, null, $"完成处理器 {index + 1}");
    }

    private async Task<string> SelectProcessorJavaAsync(string minecraftVersion, string loader, CancellationToken cancellationToken)
    {
        if (_javaSelector is null)
            throw new InvalidOperationException($"Java 选择器尚未配置，无法运行 {loader} 处理器。");

        var (minMajor, maxMajor) = GetRecommendedProcessorJavaRange(minecraftVersion);
        if (minMajor.HasValue)
        {
            var preferred = await _javaSelector.SelectAsync(
                new Version(minMajor.Value, 0),
                maxMajor.HasValue ? new Version(maxMajor.Value, int.MaxValue, int.MaxValue) : null,
                null,
                null,
                enforceVersionRange: true,
                cancellationToken);
            if (preferred is not null)
                return preferred.Entry.Installation.JavaExePath;

            var minOnly = await _javaSelector.SelectAsync(
                new Version(minMajor.Value, 0),
                null,
                null,
                null,
                enforceVersionRange: true,
                cancellationToken);
            if (minOnly is not null)
                return minOnly.Entry.Installation.JavaExePath;
        }

        var fallback = await _javaSelector.SelectAsync(null, null, null, null, enforceVersionRange: false, cancellationToken);
        if (fallback is not null)
            return fallback.Entry.Installation.JavaExePath;

        var hint = minMajor.HasValue ? $"Java {minMajor.Value}" : "兼容版本的 Java";
        throw new InvalidOperationException($"没有可用的 {hint}。请在 设置 → Java 中添加或点击扫描。");
    }

    private static (int? MinMajor, int? MaxMajor) GetRecommendedProcessorJavaRange(string minecraftVersion)
    {
        if (HmclGameVersion.Compare(minecraftVersion, "1.13") < 0) return (8, 8);
        if (HmclGameVersion.Compare(minecraftVersion, "1.17") < 0) return (8, 17);
        if (HmclGameVersion.Compare(minecraftVersion, "1.18") < 0) return (16, 17);
        if (HmclGameVersion.Compare(minecraftVersion, "1.20.5") < 0) return (17, 21);
        if (HmclGameVersion.Compare(minecraftVersion, "26.1") < 0) return (21, 25);
        return (25, null);
    }

    private static async Task RunJavaProcessAsync(
        string javaExecutable,
        string workingDirectory,
        string classpath,
        string mainClass,
        IReadOnlyList<string> arguments,
        string stepName,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = javaExecutable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-cp");
        startInfo.ArgumentList.Add(classpath);
        startInfo.ArgumentList.Add(mainClass);
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"无法启动 Java 进程（{stepName}）。");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var registration = linkedCancellation.Token.Register(() => TryKill(process));
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(linkedCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            var canceledOutput = await outputTask;
            var canceledError = await errorTask;
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException($"{stepName}运行超过 30 分钟，已终止。{TrimProcessOutput(canceledError, canceledOutput)}");
        }
        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidDataException($"{stepName}执行失败（退出码 {process.ExitCode}）。{TrimProcessOutput(error, output)}");
    }

    private static IReadOnlyDictionary<string, string> ReadProcessorArtifactHashes(params JsonArray?[] libraryGroups)
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var libraries in libraryGroups)
        {
            if (libraries is null) continue;
            foreach (var library in libraries.OfType<JsonObject>())
            {
                var coordinate = String(library, "name");
                var downloads = library["downloads"] as JsonObject;
                var artifact = downloads?["artifact"] as JsonObject;
                var hash = String(artifact, "sha1");
                if (string.IsNullOrWhiteSpace(coordinate) || string.IsNullOrWhiteSpace(hash)) continue;
                if (hash.Length != 40 || !hash.All(Uri.IsHexDigit))
                    throw new InvalidDataException($"处理器依赖 SHA-1 格式无效：{coordinate}");
                hashes[coordinate] = hash;
            }
        }
        return hashes;
    }

    private static void VerifyProcessorArtifact(string artifactSpec, string artifactPath,
        IReadOnlyDictionary<string, string> processorArtifactHashes)
    {
        var coordinate = artifactSpec.Length > 2 && artifactSpec[0] == '[' && artifactSpec[^1] == ']'
            ? artifactSpec[1..^1]
            : artifactSpec;
        if (!processorArtifactHashes.TryGetValue(coordinate, out var hash))
            throw new InvalidDataException($"处理器依赖没有清单 SHA-1，拒绝执行：{coordinate}");
        VerifyArtifactFile(artifactPath, coordinate, hash, null);
    }

    private async Task DownloadMojangMappingsAsync(string minecraftVersion, string output,
        MinecraftVersionEntry? requestMinecraft, string librariesRoot, CancellationToken cancellationToken)
    {
        var version = requestMinecraft is not null && string.Equals(requestMinecraft.Id, minecraftVersion, StringComparison.OrdinalIgnoreCase)
            ? requestMinecraft
            : (await _versions.GetVersionsAsync(cancellationToken: cancellationToken)).FirstOrDefault(item =>
                string.Equals(item.Id, minecraftVersion, StringComparison.OrdinalIgnoreCase));
        if (version is null) throw new InvalidDataException($"找不到 Minecraft 版本清单：{minecraftVersion}。");
        var bytes = await _versions.GetVersionJsonAsync(version, cancellationToken);
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        if (!document.RootElement.TryGetProperty("downloads", out var downloads)
            || !downloads.TryGetProperty("client_mappings", out var mappings)
            || mappings.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Minecraft {minecraftVersion} 没有 client_mappings 下载信息。");
        var url = String(mappings, "url");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("client_mappings 地址无效。");
        var hash = String(mappings, "sha1");
        var size = Long(mappings, "size");
        var destination = EnsureUnderRoot(librariesRoot, output);
        await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
            hash, size, null, cancellationToken);
    }

    private static Dictionary<string, string> ParseProcessorOptions(IReadOnlyList<string> arguments)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? key = null;
        foreach (var argument in arguments)
        {
            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                if (key is not null) result[key] = string.Empty;
                key = argument[2..];
            }
            else if (key is not null)
            {
                result[key] = argument;
                key = null;
            }
        }
        if (key is not null) result[key] = string.Empty;
        return result;
    }

    private async Task<string> ResolveProcessorValueAsync(string value, Dictionary<string, string> variables,
        ZipArchive archive, string root, string workRoot, string librariesRoot, string loader, CancellationToken cancellationToken)
    {
        if (value.StartsWith("'", StringComparison.Ordinal) && value.EndsWith("'", StringComparison.Ordinal) && value.Length >= 2)
            return value[1..^1];
        if (value.StartsWith("[", StringComparison.Ordinal) && value.EndsWith("]", StringComparison.Ordinal) && value.Length >= 2)
            return await ResolveArtifactAsync(value[1..^1], archive, root, workRoot, librariesRoot, loader, cancellationToken);
        if (value.StartsWith("{", StringComparison.Ordinal) && value.EndsWith("}", StringComparison.Ordinal) && value.Length >= 2)
            return variables.TryGetValue(value[1..^1], out var exact) ? exact : throw new InvalidDataException($"处理器变量不存在：{value}");
        if (LooksLikeMavenCoordinate(value))
            return await ResolveArtifactAsync(value, archive, root, workRoot, librariesRoot, loader, cancellationToken);

        var builder = new System.Text.StringBuilder();
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 1 < value.Length) { builder.Append(value[++index]); continue; }
            if (value[index] == '{' || value[index] == '[')
            {
                var close = value[index] == '{' ? '}' : ']';
                var end = value.IndexOf(close, index + 1);
                if (end < 0) throw new InvalidDataException($"处理器参数括号不完整：{value}");
                var token = value[(index + 1)..end];
                var replacement = value[index] == '{'
                    ? variables.TryGetValue(token, out var variable) ? variable : throw new InvalidDataException($"处理器变量不存在：{token}")
                    : await ResolveArtifactAsync(token, archive, root, workRoot, librariesRoot, loader, cancellationToken);
                builder.Append(replacement);
                index = end;
                continue;
            }
            if (value[index] == '\'' && value.IndexOf('\'', index + 1) is var quoteEnd && quoteEnd >= 0)
            {
                builder.Append(value[(index + 1)..quoteEnd]);
                index = quoteEnd;
                continue;
            }
            builder.Append(value[index]);
        }
        return builder.ToString();
    }

    private static bool LooksLikeMavenCoordinate(string value) =>
        value.Count(character => character == ':') >= 2
        && !value.Contains(Path.DirectorySeparatorChar)
        && !value.Contains('/')
        && !value.Contains('\\')
        && !value.Contains(' ');

    private async Task<string> ResolveDataValueAsync(string value, Dictionary<string, string> variables,
        ZipArchive archive, string root, string workRoot, string librariesRoot, string loader, CancellationToken cancellationToken)
    {
        if (value.StartsWith("[", StringComparison.Ordinal) && value.EndsWith("]", StringComparison.Ordinal)
            && value.Length > 2 && LooksLikeMavenCoordinate(value[1..^1]))
        {
            // Profile data entries name paths, often outputs that a later
            // processor creates (MAPPINGS, MOJMAPS, PATCHED, and similar).
            // Resolve the coordinate to its library path without downloading
            // it as an input artifact.
            return SafeCombine(librariesRoot, MavenPath(value[1..^1]));
        }
        if (value.StartsWith("{", StringComparison.Ordinal) || value.StartsWith("'", StringComparison.Ordinal))
            return await ResolveProcessorValueAsync(value, variables, archive, root, workRoot, librariesRoot, loader, cancellationToken);
        var embedded = FindArchiveEntry(archive, value);
        if (embedded is null) return value;
        var target = Path.Combine(workRoot, "data", SafeFilePart(Path.GetFileName(value)));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using var input = embedded.Open();
        await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true);
        await input.CopyToAsync(output, cancellationToken);
        await output.FlushAsync(cancellationToken);
        return target;
    }

    private async Task<string> ResolveArtifactAsync(string coordinate, ZipArchive archive, string root, string workRoot,
        string librariesRoot, string loader, CancellationToken cancellationToken)
    {
        var path = MavenPath(coordinate);
        var destination = SafeCombine(librariesRoot, path);
        var embedded = FindArchiveEntry(archive, "maven/" + path);
        if (embedded is not null && !File.Exists(destination))
        {
            await using (var input = embedded.Open())
            await using (var output = new FileStream(destination + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
            {
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }
            File.Move(destination + ".tmp", destination, true);
            return destination;
        }
        if (File.Exists(destination)) return destination;
        var uri = new Uri(new Uri(LoaderMavenRoot(loader)), path.Replace('\\', '/'));
        await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
            null, null, null, cancellationToken);
        return destination;
    }

    private async Task MaterializeArtifactAsync(string coordinate, ZipArchive archive, string root, string librariesRoot,
        string loader, Uri? uri, string? hash, CancellationToken cancellationToken, string? pathOverride = null,
        long? size = null, Action<long, long?, string?>? progress = null)
    {
        var path = pathOverride ?? MavenPath(coordinate);
        var destination = SafeCombine(librariesRoot, path);
        var embedded = FindArchiveEntry(archive, "maven/" + path);
        if (embedded is not null)
        {
            var temporary = destination + ".tmp";
            try
            {
                await using (var input = embedded.Open())
                await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                {
                    await input.CopyToAsync(output, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                }
                VerifyArtifactFile(temporary, coordinate, hash, size);
                File.Move(temporary, destination, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            progress?.Invoke(new FileInfo(destination).Length, size, "安装器内置库");
            return;
        }
        if (File.Exists(destination))
        {
            var info = new FileInfo(destination);
            try
            {
                VerifyArtifactFile(destination, coordinate, hash, size);
                progress?.Invoke(info.Length, size, "缓存");
                return;
            }
            catch (InvalidDataException) { }
        }
        if (uri is null) throw new InvalidDataException($"加载器库缺少下载地址：{coordinate}");
        await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
            hash, size, progress, cancellationToken);
    }

    private async Task<InstallResult> InstallLiteLoaderAsync(
        LoaderInstallRequest request,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken,
        Func<string, CancellationToken, Task>? populateDraft)
    {
        var root = Path.GetFullPath(request.GameRoot);
        var name = GameInstallService.NormalizeInstanceName(request.InstanceName);
        var finalVersion = Path.Combine(root, "versions", name);
        if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
        await _gate.WaitAsync(cancellationToken);
        var draftRoot = Path.Combine(root, ".choco", "drafts", Guid.NewGuid().ToString("N"));
        var draftVersion = Path.Combine(draftRoot, "versions", name);
        var workRoot = Path.Combine(draftRoot, "work");
        try
        {
            var baseDirectory = Path.Combine(root, "versions", request.Minecraft.Id);
            if (!File.Exists(Path.Combine(baseDirectory, request.Minecraft.Id + ".json")))
                await _games.InstallAsync(new GameInstallRequest(root, request.Minecraft, request.Minecraft.Id), progress, cancellationToken);
            Directory.CreateDirectory(draftVersion);
            Directory.CreateDirectory(workRoot);
            if (!Uri.TryCreate(request.Loader.InstallerUri, UriKind.Absolute, out var liteLoaderUri) || liteLoaderUri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("LiteLoader 元数据没有提供受信任的 HTTPS universal jar 地址。");
            var liteLoaderPath = Path.Combine(root, "libraries", "com", "mumfrey", "liteloader", request.Loader.Version, $"liteloader-{request.Loader.Version}.jar");
            await _transport.DownloadFileAsync(liteLoaderUri, DownloadCategory.Files, _settings.Current.FileSource,
                liteLoaderPath, null, null, progress, cancellationToken);
            var profile = new JsonObject
            {
                ["id"] = name,
                ["inheritsFrom"] = request.Minecraft.Id,
                ["mainClass"] = "net.minecraft.launchwrapper.Launch",
                ["minecraftArguments"] = "--tweakClass com.mumfrey.liteloader.launch.LiteLoaderTweaker",
                ["libraries"] = new JsonArray(new JsonObject { ["name"] = $"com.mumfrey:liteloader:{request.Loader.Version}" })
            };

            string? optiFineCoordinateVersion = null;
            if (request.OptiFine is not null)
            {
                optiFineCoordinateVersion = await ApplyOptiFineAsync(
                    profile, request.Minecraft, request.OptiFine, "LiteLoader", root, workRoot, progress, cancellationToken);
            }

            await File.WriteAllTextAsync(Path.Combine(draftVersion, name + ".json"), profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            var metadataDirectory = Path.Combine(draftVersion, ".choco"); Directory.CreateDirectory(metadataDirectory);
            await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "install.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1, kind = "loader", status = "completed", loader = "LiteLoader",
                loaderVersion = request.Loader.Version, optiFineVersion = optiFineCoordinateVersion,
                minecraftVersion = request.Minecraft.Id, instanceName = name, installedAt = DateTimeOffset.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

            if (populateDraft is not null)
                await populateDraft(draftVersion, cancellationToken);

            Directory.CreateDirectory(Path.Combine(root, "versions"));
            if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
            Directory.Move(draftVersion, finalVersion);
            var refreshed = await _instances.RefreshAsync(CancellationToken.None);
            var installed = refreshed.FirstOrDefault(instance => string.Equals(instance.Path, finalVersion, StringComparison.OrdinalIgnoreCase));
            if (installed is not null) await _instances.SetIconAsync(installed, "liteloader", CancellationToken.None);
            return new InstallResult(request.Minecraft.Id, finalVersion, false);
        }
        catch { TryDeleteDirectory(draftRoot); throw; }
        finally { TryDeleteDirectory(draftRoot); _gate.Release(); }
    }

    private async Task<InstallResult> InstallOptiFineStandaloneAsync(
        LoaderInstallRequest request,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken,
        Func<string, CancellationToken, Task>? populateDraft)
    {
        var root = Path.GetFullPath(request.GameRoot);
        var name = GameInstallService.NormalizeInstanceName(request.InstanceName);
        var finalVersion = Path.Combine(root, "versions", name);
        if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");

        await _gate.WaitAsync(cancellationToken);
        var draftRoot = Path.Combine(root, ".choco", "drafts", Guid.NewGuid().ToString("N"));
        var draftVersion = Path.Combine(draftRoot, "versions", name);
        var workRoot = Path.Combine(draftRoot, "work");
        var committed = false;
        try
        {
            var baseDirectory = Path.Combine(root, "versions", request.Minecraft.Id);
            if (!File.Exists(Path.Combine(baseDirectory, request.Minecraft.Id + ".json")))
            {
                progress?.Invoke(0, null, "准备基础版本");
                await _games.InstallAsync(new GameInstallRequest(root, request.Minecraft, request.Minecraft.Id), progress, cancellationToken);
            }

            Directory.CreateDirectory(draftVersion);
            Directory.CreateDirectory(workRoot);

            var profile = new JsonObject
            {
                ["id"] = name,
                ["inheritsFrom"] = request.Minecraft.Id,
                ["mainClass"] = "net.minecraft.launchwrapper.Launch",
                ["arguments"] = new JsonObject
                {
                    ["game"] = new JsonArray()
                },
                ["libraries"] = new JsonArray()
            };

            var optiFineCoordinateVersion = await ApplyOptiFineAsync(
                profile, request.Minecraft, request.Loader, baseLoader: null, root, workRoot, progress, cancellationToken);

            await File.WriteAllTextAsync(Path.Combine(draftVersion, name + ".json"),
                profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
            var metadataDirectory = Path.Combine(draftVersion, ".choco");
            Directory.CreateDirectory(metadataDirectory);
            await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "install.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                kind = "loader",
                status = "completed",
                loader = "OptiFine",
                loaderVersion = optiFineCoordinateVersion,
                optiFineVersion = optiFineCoordinateVersion,
                minecraftVersion = request.Minecraft.Id,
                instanceName = name,
                installedAt = DateTimeOffset.UtcNow
            }, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

            if (populateDraft is not null)
                await populateDraft(draftVersion, cancellationToken);

            Directory.CreateDirectory(Path.Combine(root, "versions"));
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{name}");
            Directory.Move(draftVersion, finalVersion);
            committed = true;

            var refreshed = await _instances.RefreshAsync(CancellationToken.None);
            var installed = refreshed.FirstOrDefault(instance => string.Equals(instance.Path, finalVersion, StringComparison.OrdinalIgnoreCase));
            if (installed is not null) await _instances.SetIconAsync(installed, "optifine", CancellationToken.None);
            return new InstallResult(request.Minecraft.Id, finalVersion, false);
        }
        catch
        {
            if (!committed) TryDeleteDirectory(draftRoot);
            throw;
        }
        finally
        {
            _gate.Release();
            TryDeleteDirectory(draftRoot);
        }
    }

    private async Task<string> ApplyOptiFineAsync(
        JsonObject versionJson,
        MinecraftVersionEntry minecraft,
        LoaderVersionEntry optiFineEntry,
        string? baseLoader,
        string root,
        string workRoot,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken)
    {
        var compatError = GetOptiFineCompatibilityError(minecraft.Id, baseLoader);
        if (compatError is not null) throw new InvalidOperationException(compatError);

        if (!Uri.TryCreate(optiFineEntry.InstallerUri, UriKind.Absolute, out var installerUri)
            || installerUri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("OptiFine 安装器地址无效或不是 HTTPS。");

        var (edition, release) = ParseOptiFineEditionAndRelease(optiFineEntry.Version, minecraft.Id);
        var optiFineVer = $"{minecraft.Id}_{edition}_{release}";
        var installerDirectory = Path.Combine(root, ".choco", "installers", "optifine", SafeFilePart(optiFineVer));
        var installerPath = Path.Combine(installerDirectory, "installer.jar");
        Directory.CreateDirectory(installerDirectory);

        progress?.Invoke(0, null, $"下载 OptiFine {edition} {release}");
        await _transport.DownloadFileAsync(installerUri, DownloadCategory.Files, _settings.Current.FileSource,
            installerPath, null, null, progress, cancellationToken);

        using var archive = OpenInstallerArchive(installerPath);
        VerifyOptiFineConfigClass(archive, minecraft.Id, edition, release);

        if (string.Equals(baseLoader, "Forge", StringComparison.OrdinalIgnoreCase)
            && HmclGameVersion.Compare(minecraft.Id, "1.17") >= 0
            && FindArchiveEntry(archive, "buildof.txt") is { } buildEntry)
        {
            using var reader = new StreamReader(buildEntry.Open());
            var buildText = (await reader.ReadToEndAsync(cancellationToken)).Trim();
            if (!string.IsNullOrEmpty(buildText) && string.CompareOrdinal(buildText, "20210924-190833") < 0)
                throw new InvalidDataException($"OptiFine {edition} {release} (build {buildText}) 过旧，不兼容 Forge 1.17+。");
        }

        var librariesRoot = Path.Combine(root, "libraries");
        var optiCoordinate = $"optifine:OptiFine:{optiFineVer}";
        var optiTargetPath = SafeCombine(librariesRoot, MavenPath(optiCoordinate));

        var stagedInstaller = Path.Combine(workRoot, "optifine-installer-clean.jar");
        File.Copy(installerPath, stagedInstaller, overwrite: true);
        StripOptiFineMetadataAndSignatures(stagedInstaller);

        if (FindArchiveEntry(archive, "optifine/Patcher.class") is not null)
        {
            var baseJarPath = Path.Combine(root, "versions", minecraft.Id, minecraft.Id + ".jar");
            if (!File.Exists(baseJarPath))
                throw new FileNotFoundException("基础 Minecraft client JAR 不存在，无法执行 OptiFine Patcher。", baseJarPath);

            var patchedTemp = optiTargetPath + ".tmp";
            if (File.Exists(patchedTemp)) File.Delete(patchedTemp);
            var java = await SelectProcessorJavaAsync(minecraft.Id, "OptiFine", cancellationToken);
            progress?.Invoke(0, null, $"正在应用 OptiFine {edition} {release} 补丁");
            await RunJavaProcessAsync(
                java,
                workRoot,
                stagedInstaller,
                "optifine.Patcher",
                [baseJarPath, stagedInstaller, patchedTemp],
                "OptiFine Patcher",
                cancellationToken);
            if (!File.Exists(patchedTemp))
                throw new InvalidDataException("OptiFine Patcher 未生成输出 JAR。");
            using (OpenInstallerArchive(patchedTemp)) { }
            StripOptiFineMetadataAndSignatures(patchedTemp);
            File.Move(patchedTemp, optiTargetPath, overwrite: true);
        }
        else
        {
            var copyTemp = optiTargetPath + ".tmp";
            File.Copy(stagedInstaller, copyTemp, overwrite: true);
            File.Move(copyTemp, optiTargetPath, overwrite: true);
        }

        var libraries = versionJson["libraries"] as JsonArray ?? [];
        versionJson["libraries"] = libraries;
        AddLibraryCoordinateIfMissing(libraries, optiCoordinate);

        // Extract bundled launchwrapper if provided by OptiFine installer.
        var lw2Entry = FindArchiveEntry(archive, "launchwrapper-2.0.jar");
        var lwOfEntry = FindArchiveEntry(archive, "launchwrapper-of.txt");
        if (lw2Entry is not null)
        {
            const string lwCoordinate = "optifine:launchwrapper:2.0";
            var lwTarget = SafeCombine(librariesRoot, MavenPath(lwCoordinate));
            ExtractZipEntryAtomically(lw2Entry, lwTarget);
            AddLibraryCoordinateIfMissing(libraries, lwCoordinate);
        }
        else if (lwOfEntry is not null)
        {
            using var lwReader = new StreamReader(lwOfEntry.Open());
            var lwVer = (await lwReader.ReadToEndAsync(cancellationToken)).Trim();
            if (!string.IsNullOrWhiteSpace(lwVer))
            {
                var bundledName = $"launchwrapper-of-{lwVer}.jar";
                if (FindArchiveEntry(archive, bundledName) is { } bundledLw)
                {
                    var lwCoordinate = $"optifine:launchwrapper-of:{lwVer}";
                    var lwTarget = SafeCombine(librariesRoot, MavenPath(lwCoordinate));
                    ExtractZipEntryAtomically(bundledLw, lwTarget);
                    AddLibraryCoordinateIfMissing(libraries, lwCoordinate);
                }
            }
        }
        else if (string.IsNullOrWhiteSpace(baseLoader)
            || string.Equals(String(versionJson, "mainClass"), "net.minecraft.launchwrapper.Launch", StringComparison.Ordinal))
        {
            AddLibraryCoordinateIfMissing(libraries, "net.minecraft:launchwrapper:1.12", "https://libraries.minecraft.net/");
        }

        if (string.IsNullOrWhiteSpace(baseLoader)
            || string.Equals(String(versionJson, "mainClass"), "net.minecraft.launchwrapper.Launch", StringComparison.Ordinal))
        {
            versionJson["mainClass"] ??= "net.minecraft.launchwrapper.Launch";
            AppendTweakClass(versionJson, "optifine.OptiFineTweaker");
        }

        return optiFineVer;
    }

    private static (string Edition, string Release) ParseOptiFineEditionAndRelease(string versionText, string minecraftVersion)
    {
        var trimmed = versionText.Trim();
        if (trimmed.StartsWith(minecraftVersion + "_", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[(minecraftVersion.Length + 1)..];
        var spaceIndex = trimmed.IndexOf(' ');
        if (spaceIndex > 0 && spaceIndex + 1 < trimmed.Length)
            return (trimmed[..spaceIndex].Trim(), trimmed[(spaceIndex + 1)..].Trim());
        var lastUnderscore = trimmed.LastIndexOf('_');
        if (lastUnderscore > 0 && lastUnderscore + 1 < trimmed.Length)
            return (trimmed[..lastUnderscore].Trim(), trimmed[(lastUnderscore + 1)..].Trim());
        throw new InvalidDataException($"OptiFine 版本格式无效：{versionText}");
    }

    private static void VerifyOptiFineConfigClass(ZipArchive archive, string expectedMc, string expectedEdition, string expectedRelease)
    {
        var configEntry = FindArchiveEntry(archive, "Config.class")
            ?? FindArchiveEntry(archive, "net/optifine/Config.class")
            ?? FindArchiveEntry(archive, "notch/net/optifine/Config.class")
            ?? throw new InvalidDataException("OptiFine 安装器缺少 Config.class，已停止安装。");

        byte[] classBytes;
        using (var stream = configEntry.Open())
        using (var ms = new MemoryStream())
        {
            stream.CopyTo(ms);
            classBytes = ms.ToArray();
        }

        var fields = ParseOptiFineConfigClass(classBytes);
        if (!fields.TryGetValue("MC_VERSION", out var actualMc)
            || !fields.TryGetValue("OF_EDITION", out var actualEdition)
            || !fields.TryGetValue("OF_RELEASE", out var actualRelease))
        {
            throw new InvalidDataException("OptiFine Config.class 缺少版本标识常量（MC_VERSION / OF_EDITION / OF_RELEASE）。");
        }

        if (!string.Equals(actualMc, expectedMc, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(actualEdition, expectedEdition, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(actualRelease, expectedRelease, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"OptiFine 安装包版本不匹配：期望 {expectedMc} {expectedEdition} {expectedRelease}，实际为 {actualMc} {actualEdition} {actualRelease}。");
        }
    }

    /// <summary>
    /// Reads <c>MC_VERSION</c>, <c>OF_EDITION</c>, and <c>OF_RELEASE</c> from a Java <c>Config.class</c>
    /// constant pool / field <c>ConstantValue</c> attributes without invoking JVM.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseOptiFineConfigClass(ReadOnlySpan<byte> classBytes)
    {
        if (classBytes.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(classBytes[..4]) != 0xCAFEBABEu)
            throw new InvalidDataException("OptiFine Config.class 不是有效的 Java 类文件。");

        var offset = 8; // skip magic(4) + minor(2) + major(2)
        var cpCount = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
        offset += 2;
        if (cpCount < 2) throw new InvalidDataException("OptiFine Config.class 常量池为空。");

        var utf8ByIndex = new string?[cpCount];
        var stringRefByIndex = new ushort[cpCount];
        var utf8Sequence = new List<string>();

        for (var i = 1; i < cpCount; i++)
        {
            if (offset >= classBytes.Length) throw new InvalidDataException("OptiFine Config.class 常量池截断。");
            var tag = classBytes[offset++];
            switch (tag)
            {
                case 1: // CONSTANT_Utf8
                    if (offset + 2 > classBytes.Length) throw new InvalidDataException("OptiFine Config.class UTF8 常量截断。");
                    var len = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                    offset += 2;
                    if (offset + len > classBytes.Length) throw new InvalidDataException("OptiFine Config.class UTF8 内容截断。");
                    var value = Encoding.UTF8.GetString(classBytes.Slice(offset, len));
                    offset += len;
                    utf8ByIndex[i] = value;
                    utf8Sequence.Add(value);
                    break;
                case 3: // Integer
                case 4: // Float
                case 9: // Fieldref
                case 10: // Methodref
                case 11: // InterfaceMethodref
                case 12: // NameAndType
                case 17: // Dynamic
                case 18: // InvokeDynamic
                    offset += 4;
                    break;
                case 5: // Long
                case 6: // Double
                    offset += 8;
                    i++;
                    break;
                case 8: // CONSTANT_String
                    if (offset + 2 > classBytes.Length) throw new InvalidDataException("OptiFine Config.class String 常量截断。");
                    stringRefByIndex[i] = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                    offset += 2;
                    break;
                case 7: // Class
                case 16: // MethodType
                case 19: // Module
                case 20: // Package
                    offset += 2;
                    break;
                case 15: // MethodHandle
                    offset += 3;
                    break;
                default:
                    throw new InvalidDataException($"OptiFine Config.class 包含未知常量池标签：{tag}。");
            }
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        // Try structured fields + ConstantValue attributes first.
        if (offset + 8 <= classBytes.Length)
        {
            offset += 6; // access_flags + this_class + super_class
            var ifaceCount = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
            offset += 2 + ifaceCount * 2;
            if (offset + 2 <= classBytes.Length)
            {
                var fieldCount = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                offset += 2;
                for (var f = 0; f < fieldCount && offset + 8 <= classBytes.Length; f++)
                {
                    offset += 2; // access_flags
                    var nameIndex = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                    offset += 4; // name_index + descriptor_index
                    var attrCount = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                    offset += 2;
                    var fieldName = nameIndex < cpCount ? utf8ByIndex[nameIndex] : null;
                    for (var a = 0; a < attrCount && offset + 6 <= classBytes.Length; a++)
                    {
                        var attrNameIndex = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                        var attrLen = BinaryPrimitives.ReadUInt32BigEndian(classBytes.Slice(offset + 2, 4));
                        offset += 6;
                        if (offset + attrLen > classBytes.Length) { offset = classBytes.Length; break; }
                        var attrName = attrNameIndex < cpCount ? utf8ByIndex[attrNameIndex] : null;
                        if (fieldName is "MC_VERSION" or "OF_EDITION" or "OF_RELEASE"
                            && string.Equals(attrName, "ConstantValue", StringComparison.Ordinal)
                            && attrLen == 2)
                        {
                            var constIdx = BinaryPrimitives.ReadUInt16BigEndian(classBytes.Slice(offset, 2));
                            var strIdx = constIdx < cpCount ? stringRefByIndex[constIdx] : (ushort)0;
                            var strVal = strIdx > 0 && strIdx < cpCount ? utf8ByIndex[strIdx] : null;
                            if (!string.IsNullOrWhiteSpace(strVal))
                                result[fieldName] = strVal;
                        }
                        offset += (int)attrLen;
                    }
                }
            }
        }

        // Fallback to sequential UTF-8 constant pool lookup for minimal/non-ConstantValue classes.
        foreach (var key in new[] { "MC_VERSION", "OF_EDITION", "OF_RELEASE" })
        {
            if (result.ContainsKey(key)) continue;
            for (var idx = 0; idx < utf8Sequence.Count - 1; idx++)
            {
                if (!string.Equals(utf8Sequence[idx], key, StringComparison.Ordinal)) continue;
                for (var next = idx + 1; next < utf8Sequence.Count; next++)
                {
                    var candidate = utf8Sequence[next];
                    if (candidate is "Ljava/lang/String;" or "ConstantValue") continue;
                    result[key] = candidate;
                    break;
                }
                break;
            }
        }

        return result;
    }

    private static void StripOptiFineMetadataAndSignatures(string jarPath)
    {
        using var archive = ZipFile.Open(jarPath, ZipArchiveMode.Update);
        var toDelete = archive.Entries
            .Where(entry =>
                entry.FullName.Equals("META-INF/mods.toml", StringComparison.OrdinalIgnoreCase)
                || (entry.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)
                    && (entry.FullName.EndsWith(".SF", StringComparison.OrdinalIgnoreCase)
                        || entry.FullName.EndsWith(".DSA", StringComparison.OrdinalIgnoreCase)
                        || entry.FullName.EndsWith(".RSA", StringComparison.OrdinalIgnoreCase))))
            .ToArray();
        foreach (var entry in toDelete) entry.Delete();
    }

    private static void ExtractZipEntryAtomically(ZipArchiveEntry entry, string destination)
    {
        var temp = destination + ".tmp";
        try
        {
            using (var input = entry.Open())
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, false))
                input.CopyTo(output);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void AddLibraryCoordinateIfMissing(JsonArray libraries, string coordinate, string? url = null)
    {
        if (libraries.OfType<JsonObject>().Any(item => string.Equals(String(item, "name"), coordinate, StringComparison.OrdinalIgnoreCase)))
            return;
        var obj = new JsonObject { ["name"] = coordinate };
        if (!string.IsNullOrWhiteSpace(url)) obj["url"] = url;
        libraries.Add(obj);
    }

    private static void AppendTweakClass(JsonObject versionJson, string tweaker)
    {
        if (versionJson["minecraftArguments"] is JsonValue mcArgsVal && mcArgsVal.TryGetValue<string>(out var mcArgs))
        {
            if (!mcArgs.Contains(tweaker, StringComparison.Ordinal))
                versionJson["minecraftArguments"] = string.IsNullOrWhiteSpace(mcArgs)
                    ? $"--tweakClass {tweaker}"
                    : $"{mcArgs} --tweakClass {tweaker}";
            return;
        }

        var args = versionJson["arguments"] as JsonObject ?? new JsonObject();
        versionJson["arguments"] = args;
        var game = args["game"] as JsonArray ?? new JsonArray();
        args["game"] = game;
        var already = game.OfType<JsonValue>().Any(v => v.TryGetValue<string>(out var s) && string.Equals(s, tweaker, StringComparison.Ordinal));
        if (!already)
        {
            game.Add("--tweakClass");
            game.Add(tweaker);
        }
    }

    private Uri BuildProfileUri(string loader, string minecraftVersion, string loaderVersion)
    {
        var game = Uri.EscapeDataString(minecraftVersion);
        var version = Uri.EscapeDataString(loaderVersion);
        return loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase)
            ? new Uri(DownloadEndpoints.QuiltMeta, $"versions/loader/{game}/{version}/profile/json")
            : new Uri(DownloadEndpoints.FabricMeta, $"versions/loader/{game}/{version}/profile/json");
    }

    private static IReadOnlyList<LibraryDownload> ReadLibraries(JsonElement root)
    {
        if (!root.TryGetProperty("libraries", out var array) || array.ValueKind != JsonValueKind.Array) return [];
        var result = new List<LibraryDownload>();
        foreach (var item in array.EnumerateArray())
        {
            var name = String(item, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            var downloads = item.TryGetProperty("downloads", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("artifact", out var artifact) ? artifact : default;
            var url = String(downloads, "url");
            var path = String(downloads, "path");
            var hash = String(downloads, "sha1") ?? String(item, "sha1");
            var size = Long(downloads, "size") ?? Long(item, "size");
            if (url is null)
            {
                var rootUrl = String(item, "url") ?? "https://maven.fabricmc.net/";
                if (!Uri.TryCreate(rootUrl, UriKind.Absolute, out var rootUri) || rootUri.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("加载器库地址不是 HTTPS。");
                path ??= MavenPath(name);
                url = new Uri(rootUri, path.Replace('\\', '/')).ToString();
            }
            if (path is null) path = MavenPath(name);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("加载器库地址无效。");
            if (string.IsNullOrWhiteSpace(hash)) throw new InvalidDataException($"加载器库缺少 SHA-1 校验值：{name}");
            result.Add(new LibraryDownload(uri, path, hash, size, "sha1"));
        }
        return result;
    }

    private static string MavenPath(string coordinate)
    {
        var extension = "jar";
        var at = coordinate.LastIndexOf('@');
        if (at > 0)
        {
            extension = coordinate[(at + 1)..];
            coordinate = coordinate[..at];
        }
        var parts = coordinate.Split(':');
        if (parts.Length < 3 || parts.Length > 4 || parts.Any(part => string.IsNullOrWhiteSpace(part) || part.Contains("..", StringComparison.Ordinal)))
            throw new InvalidDataException("加载器库坐标无效。");
        if (string.IsNullOrWhiteSpace(extension) || extension.Contains('/') || extension.Contains('\\') || extension.Contains("..", StringComparison.Ordinal))
            throw new InvalidDataException("加载器库扩展名无效。");
        var classifier = parts.Length > 3 ? "-" + parts[3] : string.Empty;
        return $"{parts[0].Replace('.', '/')}/{parts[1]}/{parts[2]}/{parts[1]}-{parts[2]}{classifier}.{extension}";
    }

    private static string CanonicalLoader(string loader) => loader.Equals("quilt", StringComparison.OrdinalIgnoreCase) ? "Quilt" : "Fabric";
    private static string? String(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long? Long(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt64(out var result) ? result : null;
    private static bool Bool(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> ReadVersionStrings(JsonElement root)
    {
        var result = new List<string>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray()) if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString())) result.Add(item.GetString()!);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in new[] { "versions", "release", "releases" })
                if (root.TryGetProperty(key, out var values)) result.AddRange(ReadVersionStrings(values));
        }
        return result;
    }

    private static bool NeoForgeMatchesMinecraft(string version, string minecraftVersion)
    {
        if (version.StartsWith(minecraftVersion + "-", StringComparison.OrdinalIgnoreCase)) return true;
        var parts = version.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var gameParts = minecraftVersion.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && gameParts.Length >= 3
            && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor)
            && int.TryParse(gameParts[1], out var gameMajor) && int.TryParse(gameParts[2], out var gameMinor)
            && major == gameMajor && minor == gameMinor;
    }

    private static IEnumerable<JsonElement> EnumerateObjects(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            yield return root;
            foreach (var property in root.EnumerateObject())
                foreach (var item in EnumerateObjects(property.Value)) yield return item;
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
                foreach (var nested in EnumerateObjects(item)) yield return nested;
        }
    }
    private static string SafeCombine(string root, string relative)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("加载器库路径越界。");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }
    private static void TryDeleteDirectory(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
    private sealed record LibraryDownload(Uri Url, string Path, string? Hash, long? Size, string HashAlgorithm);
}

public sealed record LoaderInstallRequest(
    string GameRoot,
    MinecraftVersionEntry Minecraft,
    LoaderVersionEntry Loader,
    string InstanceName,
    LoaderVersionEntry? OptiFine = null);
