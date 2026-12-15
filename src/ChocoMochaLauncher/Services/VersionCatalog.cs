using System.IO;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class VersionCatalog
{
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;
    private readonly string _cacheDirectory;

    public VersionCatalog(DownloadTransport transport, DownloadSettingsStore settings, string cacheDirectory)
    {
        _transport = transport;
        _settings = settings;
        _cacheDirectory = cacheDirectory;
    }

    public async Task<IReadOnlyList<MinecraftVersionEntry>> GetVersionsAsync(string? gameRoot = null, CancellationToken cancellationToken = default)
    {
        var cachePath = Path.Combine(_cacheDirectory, "version_manifest.json");
        var bytes = await _transport.GetCachedBytesAsync(
            DownloadEndpoints.MojangVersionManifest,
            DownloadCategory.VersionMetadata,
            _settings.Current.VersionSource,
            cachePath,
            TimeSpan.FromMinutes(10),
            cancellationToken);
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        if (!root.TryGetProperty("versions", out var versions) || versions.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Mojang 版本清单缺少 versions 数组。");
        var result = new List<MinecraftVersionEntry>();
        foreach (var item in versions.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var id = GetString(item, "id");
            var url = GetString(item, "url");
            var type = GetString(item, "type");
            var releaseTimeText = GetString(item, "releaseTime");
            if (id is null || id.Length > 100 || url is null || type is null ||
                !Uri.TryCreate(url, UriKind.Absolute, out var detailUri) || detailUri.Scheme != Uri.UriSchemeHttps ||
                !DateTimeOffset.TryParse(releaseTimeText, out var releaseTime)) continue;
            if (!DownloadEndpoints.Candidates(detailUri, DownloadCategory.VersionMetadata, _settings.Current.VersionSource)
                    .All(candidate => candidate.Scheme == Uri.UriSchemeHttps)) continue;
            var installed = gameRoot is not null && Directory.Exists(Path.Combine(gameRoot, "versions", id));
            result.Add(new MinecraftVersionEntry(id, type, releaseTime, detailUri, GetString(item, "sha1"), installed));
        }
        if (result.Count == 0) throw new InvalidDataException("版本清单没有有效版本条目。");
        return result;
    }

    public async Task<byte[]> GetVersionJsonAsync(MinecraftVersionEntry version, CancellationToken cancellationToken = default)
    {
        var cachePath = Path.Combine(_cacheDirectory, "versions", SafeName(version.Id) + ".json");
        return await _transport.GetCachedBytesAsync(version.Url, DownloadCategory.VersionMetadata, _settings.Current.VersionSource,
            cachePath, TimeSpan.FromDays(365), cancellationToken);
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string SafeName(string value) => string.Concat(value.Where(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'));
}
