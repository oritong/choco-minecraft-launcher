using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services.Java;

namespace ChocoMochaLauncher.Services;

/// <summary>Read-only plan for installing one Mojang version.</summary>
public sealed record GameInstallPlan(
    MinecraftVersionEntry Version,
    string GameRoot,
    string InstanceName,
    string InstanceDirectory,
    string VersionJsonUrl,
    long DownloadBytes,
    int LibraryCount,
    int AssetCount,
    bool ClientAvailable);

public sealed record GameInstallRequest(
    string GameRoot,
    MinecraftVersionEntry Version,
    string InstanceName);

/// <summary>
/// Installs Mojang client metadata and files using a draft directory. The final
/// version directory is moved into place only after every required file verifies.
/// </summary>
public sealed class GameInstallService
{
    private readonly VersionCatalog _versions;
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;
    private readonly InstanceCatalog _instances;
    private readonly DownloadQueue _queue;
    private readonly SemaphoreSlim _installGate = new(1, 1);

    public GameInstallService(
        VersionCatalog versions,
        DownloadTransport transport,
        DownloadSettingsStore settings,
        InstanceCatalog instances,
        DownloadQueue queue,
        JavaSelector? javaSelector = null)
    {
        _versions = versions;
        _transport = transport;
        _settings = settings;
        _instances = instances;
        _queue = queue;
        _ = javaSelector;
    }

    public async Task<GameInstallPlan> PlanAsync(GameInstallRequest request, CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);
        var root = NormalizeRoot(request.GameRoot);
        var name = NormalizeInstanceName(request.InstanceName);
        var versionBytes = await _versions.GetVersionJsonAsync(request.Version, cancellationToken);
        using var document = ParseVersionJson(versionBytes);
        var details = ReadDetails(document.RootElement, request.Version.Id);
        var instanceDirectory = Path.Combine(root, "versions", name);
        var duplicate = Directory.Exists(instanceDirectory);
        if (duplicate) throw new InvalidOperationException($"实例已存在：{name}");
        var size = details.Client?.Size ?? 0;
        size += details.Libraries.Sum(item => item.Size ?? 0);
        size += details.AssetIndex?.Size ?? 0;
        return new GameInstallPlan(request.Version, root, name, instanceDirectory, request.Version.Url.ToString(),
            size, details.Libraries.Count, details.AssetCount, details.Client is not null);
    }

    public Guid EnqueueInstall(GameInstallRequest request)
    {
        return _queue.Enqueue($"安装 Minecraft {request.Version.Id}", async context =>
        {
            context.SetState(DownloadTaskState.Resolving);
            await InstallAsync(request, (received, total, source) => context.Report(received, total, source), context.CancellationToken);
        });
    }

    public async Task<InstallResult> InstallAsync(
        GameInstallRequest request,
        Action<long, long?, string?>? progress = null,
        CancellationToken cancellationToken = default,
        Func<string, CancellationToken, Task>? populateDraft = null)
    {
        var plan = await PlanAsync(request, cancellationToken);
        await _installGate.WaitAsync(cancellationToken);
        var draftId = Guid.NewGuid().ToString("N");
        var draftRoot = Path.Combine(plan.GameRoot, ".choco", "drafts", draftId);
        var draftVersion = Path.Combine(draftRoot, "versions", plan.InstanceName);
        var finalVersion = plan.InstanceDirectory;
        var committed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(draftVersion);
            Directory.CreateDirectory(Path.Combine(draftRoot, "libraries"));
            Directory.CreateDirectory(Path.Combine(draftRoot, "assets", "indexes"));
            var probe = Path.Combine(plan.GameRoot, ".choco", ".write-test-" + draftId);
            await File.WriteAllTextAsync(probe, "ok", cancellationToken);
            File.Delete(probe);

            var versionBytes = await _versions.GetVersionJsonAsync(request.Version, cancellationToken);
            if (!string.IsNullOrWhiteSpace(request.Version.Sha1))
            {
                var actual = Convert.ToHexString(SHA1.HashData(versionBytes)).ToLowerInvariant();
                if (!actual.Equals(request.Version.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("版本 JSON 的 SHA-1 校验失败。");
            }
            using var document = ParseVersionJson(versionBytes);
            var details = ReadDetails(document.RootElement, request.Version.Id);
            var total = EstimateTotal(details);
            var progressTracker = new DownloadProgressTracker(total, progress);

            var manifestPath = Path.Combine(draftVersion, plan.InstanceName + ".json");
            await File.WriteAllBytesAsync(manifestPath, versionBytes, cancellationToken);
            if (details.Client is not null)
            {
                var clientPath = Path.Combine(draftVersion, plan.InstanceName + ".jar");
                await DownloadVerifiedAsync(details.Client, clientPath, progressTracker.CreateFileReporter(), cancellationToken);
            }

            var librariesRoot = Path.Combine(plan.GameRoot, "libraries");
            var libraryTargets = details.Libraries
                .Select(library => (Descriptor: library, Destination: SafeCombine(librariesRoot, library.RelativePath ?? MavenPath(library.Name, library.Url))))
                .GroupBy(item => item.Destination, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
            if (libraryTargets.Length > 0)
            {
                using var libGate = new SemaphoreSlim(4, 4);
                var libTasks = libraryTargets.Select(async item =>
                {
                    await libGate.WaitAsync(cancellationToken);
                    try
                    {
                        await DownloadVerifiedAsync(item.Descriptor, item.Destination, progressTracker.CreateFileReporter(), cancellationToken);
                    }
                    finally { libGate.Release(); }
                }).ToArray();
                await Task.WhenAll(libTasks);
            }

            if (details.AssetIndex is not null)
            {
                var indexPath = Path.Combine(plan.GameRoot, "assets", "indexes", details.AssetIndex.Id + ".json");
                await DownloadVerifiedAsync(details.AssetIndex, indexPath, progressTracker.CreateFileReporter(), cancellationToken);
                await DownloadAssetsAsync(details.AssetIndex, indexPath, plan.GameRoot, progressTracker, cancellationToken);
            }

            if (populateDraft is not null)
                await populateDraft(draftVersion, cancellationToken);

            var metadataDirectory = Path.Combine(draftVersion, ".choco");
            Directory.CreateDirectory(metadataDirectory);
            var installMetadata = new InstallMetadata
            {
                SchemaVersion = 1,
                Kind = "minecraft",
                Status = "completed",
                VersionId = request.Version.Id,
                InstanceName = plan.InstanceName,
                InstalledAt = DateTimeOffset.UtcNow
            };
            await File.WriteAllTextAsync(Path.Combine(metadataDirectory, "install.json"),
                JsonSerializer.Serialize(installMetadata, JsonOptions), cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(plan.GameRoot, "versions"));
            if (Directory.Exists(finalVersion)) throw new InvalidOperationException($"实例已存在：{plan.InstanceName}");
            Directory.Move(draftVersion, finalVersion);
            committed = true;
            try
            {
                var refreshed = await _instances.RefreshAsync(CancellationToken.None);
                var installed = refreshed.FirstOrDefault(instance => string.Equals(instance.Path, finalVersion, StringComparison.OrdinalIgnoreCase));
                if (installed is not null) await _instances.SetIconAsync(installed, "vanilla", CancellationToken.None);
                return new InstallResult(request.Version.Id, finalVersion, false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                installMetadata.Status = "installed-scan-warning";
                installMetadata.Error = exception.Message;
                await File.WriteAllTextAsync(Path.Combine(finalVersion, ".choco", "install.json"),
                    JsonSerializer.Serialize(installMetadata, JsonOptions), CancellationToken.None);
                return new InstallResult(request.Version.Id, finalVersion, false, $"实例已提交，但刷新实例列表失败：{exception.Message}");
            }
        }
        catch
        {
            if (!committed) TryDeleteDirectory(draftRoot);
            throw;
        }
        finally
        {
            _installGate.Release();
            if (!committed) TryDeleteDirectory(draftRoot);
            TryDeleteDirectory(Path.Combine(plan.GameRoot, ".choco", "drafts", draftId));
        }
    }

    private async Task DownloadAssetsAsync(
        DownloadDescriptor indexDescriptor,
        string indexPath,
        string gameRoot,
        DownloadProgressTracker progressTracker,
        CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(indexPath, cancellationToken));
        if (!document.RootElement.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object) return;
        var entries = new List<(string Hash, long? Size)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var count = 0;
        foreach (var property in objects.EnumerateObject())
        {
            if (++count > 100_000) throw new InvalidDataException("资源索引条目过多。");
            if (!property.Value.TryGetProperty("hash", out var hashElement)) continue;
            var hash = hashElement.GetString();
            if (string.IsNullOrWhiteSpace(hash) || hash.Length != 40 || !hash.All(Uri.IsHexDigit)) continue;
            if (!seen.Add(hash)) continue;
            var size = property.Value.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var parsed) ? parsed : (long?)null;
            entries.Add((hash, size));
        }
        progressTracker.AddToTotal(entries.Sum(item => item.Size ?? 0));
        if (entries.Count == 0) return;

        var assetsRoot = Path.Combine(gameRoot, "assets");
        using var assetGate = new SemaphoreSlim(6, 6);
        var tasks = entries.Select(async item =>
        {
            await assetGate.WaitAsync(cancellationToken);
            try
            {
                var relative = Path.Combine("objects", item.Hash[..2], item.Hash);
                var destination = SafeCombine(assetsRoot, relative);
                var uri = new Uri(DownloadEndpoints.MojangAssets, item.Hash[..2] + "/" + item.Hash);
                await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
                    item.Hash, item.Size, progressTracker.CreateFileReporter(), cancellationToken);
            }
            finally { assetGate.Release(); }
        }).ToArray();
        await Task.WhenAll(tasks);
    }

    private async Task DownloadVerifiedAsync(DownloadDescriptor descriptor, string destination, Action<long, long?, string?> report, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(descriptor.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("下载地址必须使用 HTTPS。");
        await _transport.DownloadFileAsync(uri, DownloadCategory.Files, _settings.Current.FileSource, destination,
            descriptor.Sha1, descriptor.Size, report, cancellationToken);
    }

    private static long EstimateTotal(VersionDetails details) =>
        (details.Client?.Size ?? 0) + details.Libraries.Sum(item => item.Size ?? 0) + (details.AssetIndex?.Size ?? 0);

    private static VersionDetails ReadDetails(JsonElement root, string expectedId)
    {
        var id = StringProperty(root, "id") ?? expectedId;
        if (!string.Equals(id, expectedId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("版本清单 ID 与请求不一致。");
        var client = root.TryGetProperty("downloads", out var rootDownloads) && rootDownloads.ValueKind == JsonValueKind.Object
            ? ReadDownload(rootDownloads, "client")
            : ReadDownload(root, "client");
        var libraries = new List<DownloadDescriptor>();
        if (root.TryGetProperty("libraries", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                if (!AppliesToWindows(item)) continue;
                if (!item.TryGetProperty("downloads", out var downloads) || downloads.ValueKind != JsonValueKind.Object) continue;
                var name = StringProperty(item, "name");
                var artifact = ReadDownload(downloads, "artifact");
                if (artifact is not null)
                    libraries.Add(artifact with { Name = name ?? artifact.Name });

                if (item.TryGetProperty("natives", out var natives) && natives.ValueKind == JsonValueKind.Object
                    && StringProperty(natives, "windows") is { Length: > 0 } classifierTemplate
                    && downloads.TryGetProperty("classifiers", out var classifiers) && classifiers.ValueKind == JsonValueKind.Object)
                {
                    var archBits = Environment.Is64BitOperatingSystem ? "64" : "32";
                    var classifierKey = classifierTemplate.Replace("${arch}", archBits, StringComparison.OrdinalIgnoreCase);
                    var nativeArtifact = ReadDownload(classifiers, classifierKey);
                    if (nativeArtifact is not null)
                    {
                        var nativeName = string.IsNullOrWhiteSpace(name) ? classifierKey : $"{name}:{classifierKey}";
                        libraries.Add(nativeArtifact with { Name = nativeName });
                    }
                }
            }
        }
        DownloadDescriptor? assetIndex = null;
        if (root.TryGetProperty("assetIndex", out var asset) && asset.ValueKind == JsonValueKind.Object)
        {
            var url = StringProperty(asset, "url");
            if (url is not null) assetIndex = new DownloadDescriptor(url, StringProperty(asset, "sha1"), Int64Property(asset, "size"), StringProperty(asset, "id") ?? "legacy", "assetIndex");
        }
        int? requiredJavaMajor = null;
        if (root.TryGetProperty("javaVersion", out var javaVersion) && javaVersion.ValueKind == JsonValueKind.Object
            && javaVersion.TryGetProperty("majorVersion", out var major) && major.TryGetInt32(out var parsedMajor))
            requiredJavaMajor = parsedMajor;
        return new VersionDetails(client, libraries, assetIndex) { RequiredJavaMajor = requiredJavaMajor };
    }

    private static bool AppliesToWindows(JsonElement library)
    {
        if (!library.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() == 0)
            return true;

        var allowed = false;
        foreach (var rule in rules.EnumerateArray())
        {
            if (rule.ValueKind != JsonValueKind.Object) continue;
            if (!RuleMatchesCurrentWindows(rule)) continue;
            var action = StringProperty(rule, "action");
            if (string.Equals(action, "allow", StringComparison.OrdinalIgnoreCase)) allowed = true;
            else if (string.Equals(action, "disallow", StringComparison.OrdinalIgnoreCase)) allowed = false;
        }
        return allowed;
    }

    private static bool RuleMatchesCurrentWindows(JsonElement rule)
    {
        if (rule.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Object && features.EnumerateObject().Any())
            return false;
        if (!rule.TryGetProperty("os", out var os) || os.ValueKind != JsonValueKind.Object)
            return true;

        var osName = StringProperty(os, "name");
        if (!string.IsNullOrWhiteSpace(osName) && !string.Equals(osName, "windows", StringComparison.OrdinalIgnoreCase))
            return false;

        var osArch = StringProperty(os, "arch");
        if (!string.IsNullOrWhiteSpace(osArch))
        {
            var currentArch = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X86 => "x86",
                Architecture.Arm64 => "arm64",
                _ => "x64"
            };
            if (string.Equals(osArch, "x86_64", StringComparison.OrdinalIgnoreCase)) osArch = "x64";
            if (!string.Equals(osArch, currentArch, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static DownloadDescriptor? ReadDownload(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.Object) return null;
        var url = StringProperty(item, "url");
        var relativePath = StringProperty(item, "path")?.Replace('/', Path.DirectorySeparatorChar);
        return string.IsNullOrWhiteSpace(url) ? null : new DownloadDescriptor(url, StringProperty(item, "sha1"), Int64Property(item, "size"), name, name, relativePath);
    }

    private static JsonDocument ParseVersionJson(byte[] bytes) => JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
    private static string? StringProperty(JsonElement root, string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long? Int64Property(JsonElement root, string name) => root.TryGetProperty(name, out var value) && value.TryGetInt64(out var result) ? result : null;

    private static string MavenPath(string? name, string url)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            var parts = name.Split(':');
            if (parts.Length >= 3 && parts.All(part => part.Length > 0 && part.Length < 200 && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0))
            {
                var classifier = parts.Length >= 4 ? $"-{parts[3]}" : string.Empty;
                var extension = parts.Length >= 5 ? $".{parts[4]}" : ".jar";
                return Path.Combine(parts[0].Replace('.', Path.DirectorySeparatorChar), parts[1], parts[2], parts[1] + "-" + parts[2] + classifier + extension);
            }
        }
        var uri = new Uri(url);
        return uri.AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
    }

    private static string SafeCombine(string root, string relative)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relative));
        if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("下载路径越界。");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    private static string NormalizeRoot(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("请先选择游戏文件夹。", nameof(value));
        var path = Path.GetFullPath(value);
        Directory.CreateDirectory(path);
        return path;
    }

    public static string NormalizeInstanceName(string value)
    {
        var name = value.Trim();
        if (name.Length is < 1 or > 80 || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("实例名称包含非法字符或长度不合适。", nameof(value));
        return name;
    }

    private static void ValidateRequest(GameInstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Version);
        NormalizeInstanceName(request.InstanceName);
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private sealed class DownloadProgressTracker(long totalBytes, Action<long, long?, string?>? progress)
    {
        private long _downloadedBytes;
        private long _totalBytes = totalBytes;

        public Action<long, long?, string?> CreateFileReporter()
        {
            long last = 0;
            object fileGate = new();
            return (received, _, source) =>
            {
                long delta;
                lock (fileGate)
                {
                    if (received <= last) return;
                    delta = received - last;
                    last = received;
                }
                var current = Interlocked.Add(ref _downloadedBytes, delta);
                var total = Interlocked.Read(ref _totalBytes);
                progress?.Invoke(current, total > 0 ? total : null, source);
            };
        }

        public void AddToTotal(long bytes)
        {
            if (bytes > 0) Interlocked.Add(ref _totalBytes, bytes);
        }
    }

    private sealed record VersionDetails(DownloadDescriptor? Client, IReadOnlyList<DownloadDescriptor> Libraries, DownloadDescriptor? AssetIndex)
    {
        public int AssetCount { get; init; }
        public int? RequiredJavaMajor { get; init; }
    }

    private sealed record DownloadDescriptor(string Url, string? Sha1, long? Size, string Name, string Id, string? RelativePath = null);

    private sealed class InstallMetadata
    {
        public int SchemaVersion { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? Error { get; set; }
        public string VersionId { get; set; } = string.Empty;
        public string InstanceName { get; set; } = string.Empty;
        public DateTimeOffset InstalledAt { get; set; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
}
