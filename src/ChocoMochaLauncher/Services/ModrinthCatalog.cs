using System.IO;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>Read-only Modrinth catalog client. File downloads remain delegated to the common transport.</summary>
public sealed class ModrinthCatalog : ICommunityCatalog
{
    private static readonly Uri ApiRoot = DownloadEndpoints.ModrinthApi;
    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _settings;

    public ModrinthCatalog(DownloadTransport transport, DownloadSettingsStore settings)
    {
        _transport = transport;
        _settings = settings;
    }

    public CommunitySource Source => CommunitySource.Modrinth;
    public bool IsConfigured => true;

    public async Task<CommunityProviderSearchPage> SearchAsync(CommunitySearchRequest request, CancellationToken cancellationToken = default)
    {
        var projectType = request.Type switch
        {
            CommunityResourceType.Mod => "mod",
            CommunityResourceType.ResourcePack => "resourcepack",
            CommunityResourceType.ShaderPack => "shader",
            CommunityResourceType.DataPack => "datapack",
            CommunityResourceType.Modpack => "modpack",
            _ => throw new ArgumentOutOfRangeException(nameof(request.Type))
        };
        var facets = new List<string[]> { new[] { "project_type:" + projectType } };
        if (!string.IsNullOrWhiteSpace(request.MinecraftVersion)) facets.Add(new[] { "versions:" + request.MinecraftVersion });
        if (!string.IsNullOrWhiteSpace(request.Loader)) facets.Add(new[] { "categories:" + request.Loader.ToLowerInvariant() });
        var category = CommunityCategoryCatalog.Find(request.Type, request.CategoryKey);
        if (!string.IsNullOrWhiteSpace(request.CategoryKey) && string.IsNullOrWhiteSpace(category?.ModrinthTag))
            return new CommunityProviderSearchPage([], 0);
        if (!string.IsNullOrWhiteSpace(category?.ModrinthTag)) facets.Add(new[] { "categories:" + category.ModrinthTag });
        var index = request.Sort switch { CommunitySort.Downloads => "downloads", CommunitySort.Updated => "updated", _ => "relevance" };
        var parameters = new List<string> { $"offset={Math.Max(0, request.Offset)}", $"limit={Math.Clamp(request.Limit, 1, 100)}", $"index={index}", $"facets={Uri.EscapeDataString(JsonSerializer.Serialize(facets))}" };
        if (!string.IsNullOrWhiteSpace(request.Query)) parameters.Add("query=" + Uri.EscapeDataString(request.Query.Trim()));
        var uri = new Uri(ApiRoot, "search?" + string.Join('&', parameters));
        using var document = await GetJsonAsync(uri, cancellationToken);
        if (!document.RootElement.TryGetProperty("hits", out var hits) || hits.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Modrinth 搜索结果缺少 hits 数组。");
        var projects = new List<CommunityProject>();
        foreach (var hit in hits.EnumerateArray())
        {
            var id = String(hit, "project_id");
            var title = String(hit, "title");
            var slug = String(hit, "slug");
            if (id is null || title is null || slug is null) continue;
            projects.Add(new CommunityProject("modrinth", id, request.Type, slug, title, null,
                String(hit, "author") ?? "未知作者", String(hit, "description"), String(hit, "icon_url"),
                Number(hit, "downloads"), Date(hit, "date_modified"), Strings(hit, "categories"), Strings(hit, "versions"), Strings(hit, "loaders")));
        }
        var total = document.RootElement.TryGetProperty("total_hits", out var totalNode) && totalNode.TryGetInt32(out var count) ? count : projects.Count;
        return new CommunityProviderSearchPage(projects, total);
    }

    public async Task<IReadOnlyList<CommunityProject>> SearchAsync(
        CommunityResourceType type,
        string query,
        CancellationToken cancellationToken = default,
        string? gameVersion = null,
        string? loader = null)
    {
        if (type is not (CommunityResourceType.Mod or CommunityResourceType.ResourcePack or CommunityResourceType.ShaderPack or CommunityResourceType.DataPack or CommunityResourceType.Modpack))
            throw new ArgumentOutOfRangeException(nameof(type));
        var projectType = type switch
        {
            CommunityResourceType.Mod => "mod",
            CommunityResourceType.ResourcePack => "resourcepack",
            CommunityResourceType.ShaderPack => "shader",
            CommunityResourceType.DataPack => "datapack",
            CommunityResourceType.Modpack => "modpack",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var selectedFacets = new List<string> { "project_type:" + projectType };
        if (!string.IsNullOrWhiteSpace(gameVersion)) selectedFacets.Add("versions:" + gameVersion);
        if (!string.IsNullOrWhiteSpace(loader)) selectedFacets.Add("categories:" + loader.ToLowerInvariant());
        var facets = JsonSerializer.Serialize(new[] { selectedFacets.ToArray() });
        var queryPart = string.IsNullOrWhiteSpace(query) ? string.Empty : "&query=" + Uri.EscapeDataString(query.Trim());
        var index = string.IsNullOrWhiteSpace(query) ? "downloads" : "relevance";
        var uri = new Uri(ApiRoot, $"search?facets={Uri.EscapeDataString(facets)}&limit=20&index={index}{queryPart}");
        using var document = await GetJsonAsync(uri, cancellationToken);
        if (!document.RootElement.TryGetProperty("hits", out var hits) || hits.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Modrinth 搜索结果缺少 hits 数组。");
        var results = new List<CommunityProject>();
        foreach (var hit in hits.EnumerateArray())
        {
            var id = String(hit, "project_id");
            var title = String(hit, "title");
            var slug = String(hit, "slug");
            if (id is null || title is null || slug is null) continue;
            results.Add(new CommunityProject(
                "modrinth", id, type, slug, title, null,
                String(hit, "author") ?? "未知作者",
                String(hit, "description"), String(hit, "icon_url"),
                Number(hit, "downloads"), Date(hit, "date_modified"),
                Strings(hit, "categories"), Strings(hit, "versions"), Strings(hit, "loaders")));
        }
        return results;
    }

    public async Task<IReadOnlyList<CommunityFile>> GetFilesAsync(CommunityProject project, string? gameVersion = null, string? loader = null, CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(gameVersion)) query.Add("game_versions=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { gameVersion })));
        if (!string.IsNullOrWhiteSpace(loader)) query.Add("loaders=" + Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loader.ToLowerInvariant() })));
        var uri = new Uri(ApiRoot, "project/" + Uri.EscapeDataString(project.ProjectId) + "/version" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query)));
        using var document = await GetJsonAsync(uri, cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Modrinth 版本响应格式无效。");
        var files = new List<CommunityFile>();
        foreach (var version in document.RootElement.EnumerateArray())
        {
            var versionId = String(version, "id");
            if (versionId is null || !version.TryGetProperty("files", out var variants) || variants.ValueKind != JsonValueKind.Array) continue;
            var file = variants.EnumerateArray().FirstOrDefault(item => item.TryGetProperty("primary", out var primary) && primary.ValueKind == JsonValueKind.True);
            if (file.ValueKind == JsonValueKind.Undefined) file = variants.EnumerateArray().FirstOrDefault();
            var name = String(file, "filename");
            var url = String(file, "url");
            if (name is null || url is null || !Uri.TryCreate(url, UriKind.Absolute, out var downloadUri) || downloadUri.Scheme != Uri.UriSchemeHttps) continue;
            var hashes = new List<HashValue>();
            if (file.TryGetProperty("hashes", out var hashObject) && hashObject.ValueKind == JsonValueKind.Object)
                foreach (var hash in hashObject.EnumerateObject())
                    if (hash.Value.ValueKind == JsonValueKind.String && hash.Name is "sha1" or "sha512") hashes.Add(new HashValue(hash.Name, hash.Value.GetString()!));
            if (hashes.Count == 0) continue;
            files.Add(new CommunityFile("modrinth", project.ProjectId, versionId,
                String(version, "name") ?? String(version, "version_number") ?? versionId,
                name, url, null, Number(file, "size"), hashes,
                Strings(version, "game_versions"), Strings(version, "loaders"),
                String(version, "version_type") ?? "release", Date(version, "date_published"),
                file.TryGetProperty("primary", out var isPrimary) && isPrimary.ValueKind == JsonValueKind.True));
        }
        return files;
    }

    private async Task<JsonDocument> GetJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        var text = await _transport.GetTextAsync(uri, DownloadCategory.CommunityMetadata, _settings.Current.CommunitySource, cancellationToken);
        try { return JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 48 }); }
        catch (JsonException exception) { throw new InvalidDataException("Modrinth 返回了无效 JSON。", exception); }
    }

    private static string? String(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long Number(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
    private static DateTimeOffset Date(JsonElement element, string name) => DateTimeOffset.TryParse(String(element, name), out var date) ? date : DateTimeOffset.MinValue;
    private static IReadOnlyList<string> Strings(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToArray()
            : [];
}
