using System.Net;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed record CurseForgeResolvedModpackFile(
    int ProjectId,
    int FileId,
    string FileName,
    string? DownloadUrl,
    long? Size,
    string? Sha1,
    string? Md5,
    int? ClassId);

public sealed class CurseForgeCatalog : ICommunityCatalog
{
    private static readonly HttpClient DefaultHttp = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly HttpClient _http;
    private readonly DownloadSettingsStore _settings;

    public CurseForgeCatalog(DownloadSettingsStore settings, HttpMessageHandler? handler = null)
    {
        _settings = settings;
        _http = handler is null ? DefaultHttp : new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    public CommunitySource Source => CommunitySource.CurseForge;
    public bool IsConfigured => true;

    public async Task<CommunityProviderSearchPage> SearchAsync(CommunitySearchRequest request, CancellationToken cancellationToken = default)
    {
        var category = CommunityCategoryCatalog.Find(request.Type, request.CategoryKey);
        if (!string.IsNullOrWhiteSpace(request.CategoryKey) && category?.CurseForgeId is null)
            return new CommunityProviderSearchPage([], 0);
        var key = Environment.GetEnvironmentVariable("CHOCO_CURSEFORGE_API_KEY")?.Trim();
        if (string.IsNullOrEmpty(key)) key = Unprotect(_settings.Current.ProtectedCurseForgeApiKey);
        var official = BuildUri(DownloadEndpoints.CurseForgeApi, request);
        if (!string.IsNullOrWhiteSpace(key))
        {
            try { return await RequestAsync(_http, official, key, request.Type, cancellationToken); }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidDataException)
            {
                var mirrorResult = await RequestAsync(_http, BuildUri(DownloadEndpoints.CurseForgeMirror, request), null, request.Type, cancellationToken);
                return mirrorResult;
            }
        }

        return await RequestAsync(_http, BuildUri(DownloadEndpoints.CurseForgeMirror, request), null, request.Type, cancellationToken);
    }

    public async Task<IReadOnlyList<CurseForgeResolvedModpackFile>> ResolveModpackFilesAsync(
        IReadOnlyList<(int ProjectId, int FileId)> references,
        CancellationToken cancellationToken = default)
    {
        if (references.Count == 0) return [];
        var key = Environment.GetEnvironmentVariable("CHOCO_CURSEFORGE_API_KEY")?.Trim();
        if (string.IsNullOrEmpty(key)) key = Unprotect(_settings.Current.ProtectedCurseForgeApiKey);

        var fileIds = references.Select(r => r.FileId).Distinct().ToArray();
        var filesById = new Dictionary<int, (int ModId, string FileName, string? DownloadUrl, long? Size, string? Sha1, string? Md5)>();

        foreach (var chunk in fileIds.Chunk(100))
        {
            var payload = JsonSerializer.Serialize(new { fileIds = chunk });
            try
            {
                using var doc = await PostJsonWithFallbackAsync("mods/files", payload, key, cancellationToken);
                if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in data.EnumerateArray())
                    {
                        if (ParseFileItem(item) is { } parsed)
                            filesById[parsed.FileId] = (parsed.ModId, parsed.FileName, parsed.DownloadUrl, parsed.Size, parsed.Sha1, parsed.Md5);
                    }
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidDataException)
            {
                // Fall back to per-file GET below for missing IDs.
            }
        }

        var missing = references.Where(r => !filesById.ContainsKey(r.FileId)).Distinct().ToArray();
        if (missing.Length > 0)
        {
            using var sem = new SemaphoreSlim(4, 4);
            var tasks = missing.Select(async pair =>
            {
                await sem.WaitAsync(cancellationToken);
                try
                {
                    using var doc = await GetJsonWithFallbackAsync($"mods/{pair.ProjectId}/files/{pair.FileId}", key, cancellationToken);
                    if (doc.RootElement.TryGetProperty("data", out var data) && ParseFileItem(data) is { } parsed)
                    {
                        lock (filesById)
                            filesById[parsed.FileId] = (parsed.ModId, parsed.FileName, parsed.DownloadUrl, parsed.Size, parsed.Sha1, parsed.Md5);
                    }
                }
                finally { sem.Release(); }
            }).ToArray();
            await Task.WhenAll(tasks);
        }

        // Best-effort lookup of project classId (mods vs resourcepacks vs shaderpacks).
        var classByModId = new Dictionary<int, int>();
        var modIds = references.Select(r => r.ProjectId).Distinct().ToArray();
        foreach (var chunk in modIds.Chunk(100))
        {
            var payload = JsonSerializer.Serialize(new { modIds = chunk });
            try
            {
                using var doc = await PostJsonWithFallbackAsync("mods", payload, key, cancellationToken);
                if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in data.EnumerateArray())
                    {
                        var modId = Int(item, "id");
                        var classId = Int(item, "classId");
                        if (modId.HasValue && classId.HasValue)
                            classByModId[modId.Value] = classId.Value;
                    }
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidDataException)
            {
                break;
            }
        }

        var result = new List<CurseForgeResolvedModpackFile>(references.Count);
        foreach (var (projectId, fileId) in references)
        {
            if (!filesById.TryGetValue(fileId, out var info))
                throw new InvalidDataException($"无法从 CurseForge 解析文件信息：项目 {projectId}，文件 {fileId}。");
            var classId = classByModId.TryGetValue(projectId, out var foundClass) ? foundClass : (int?)null;
            result.Add(new CurseForgeResolvedModpackFile(projectId, fileId, info.FileName, info.DownloadUrl, info.Size, info.Sha1, info.Md5, classId));
        }
        return result;
    }

    public async Task<IReadOnlyList<CommunityFile>> GetFilesAsync(CommunityProject project, string? minecraftVersion, string? loader, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(project.ProjectId, out var modId)) return [];
        var query = new List<string> { "pageSize=50", "index=0" };
        if (!string.IsNullOrWhiteSpace(minecraftVersion)) query.Add("gameVersion=" + Uri.EscapeDataString(minecraftVersion));
        if (LoaderType(loader) is { } type) query.Add("modLoaderType=" + type);
        var relative = $"mods/{modId}/files?{string.Join('&', query)}";
        var key = Environment.GetEnvironmentVariable("CHOCO_CURSEFORGE_API_KEY")?.Trim();
        if (string.IsNullOrEmpty(key)) key = Unprotect(_settings.Current.ProtectedCurseForgeApiKey);
        JsonDocument document = await GetJsonWithFallbackAsync(relative, key, cancellationToken);

        using (document)
        {
            var result = new List<CommunityFile>();
            if (!document.RootElement.TryGetProperty("data", out var files) || files.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in files.EnumerateArray())
            {
                var id = Int(item, "id");
                var name = Str(item, "fileName");
                var url = Str(item, "downloadUrl");
                if (id is null || name is null || url is null || !Uri.TryCreate(url, UriKind.Absolute, out var download) || download.Scheme != Uri.UriSchemeHttps) continue;
                var hashes = new List<HashValue>();
                if (item.TryGetProperty("hashes", out var hashArray) && hashArray.ValueKind == JsonValueKind.Array)
                    foreach (var hash in hashArray.EnumerateArray())
                        if (Str(hash, "value") is { } value)
                        {
                            var algo = Int(hash, "algo");
                            if (algo == 1) hashes.Add(new HashValue("sha1", value));
                            else if (algo == 2) hashes.Add(new HashValue("md5", value));
                        }
                var gameVersions = Strings(item, "gameVersions");
                var loaderNames = Ints(item, "sortableGameVersions").Select(value => LoaderName(value)).Where(value => value is not null).Cast<string>().Distinct().ToArray();
                result.Add(new CommunityFile("curseforge", project.ProjectId, id.Value.ToString(), Str(item, "displayName") ?? name,
                    name, download.ToString(), null, Long(item, "fileLength"), hashes, gameVersions, loaderNames,
                    Str(item, "releaseType") ?? "release", Date(item, "fileDate"), item.TryGetProperty("isAvailable", out var available) && available.ValueKind == JsonValueKind.True));
            }
            return result;
        }
    }

    public static string? Protect(string? value) => DpapiSecretProtector.Protect(value);

    private static string? Unprotect(string? value) => DpapiSecretProtector.Unprotect(value);

    private static Uri BuildUri(Uri root, CommunitySearchRequest request)
    {
        var classId = request.Type switch
        {
            CommunityResourceType.Mod => 6,
            CommunityResourceType.Modpack => 4471,
            CommunityResourceType.ResourcePack => 12,
            CommunityResourceType.ShaderPack => 6552,
            CommunityResourceType.DataPack => 6945,
            _ => 6
        };
        var query = new List<string> { "gameId=432", $"classId={classId}", "sortField=2", "sortOrder=desc", $"pageSize={Math.Clamp(request.Limit, 1, 50)}", $"index={Math.Max(0, request.Offset)}" };
        if (!string.IsNullOrWhiteSpace(request.Query)) query.Add("searchFilter=" + Uri.EscapeDataString(request.Query.Trim()));
        if (!string.IsNullOrWhiteSpace(request.MinecraftVersion)) query.Add("gameVersion=" + Uri.EscapeDataString(request.MinecraftVersion));
        if (CommunityCategoryCatalog.Find(request.Type, request.CategoryKey)?.CurseForgeId is { } category) query.Add("categoryId=" + category);
        if (LoaderType(request.Loader) is { } loader) query.Add("modLoaderType=" + loader);
        var path = root == DownloadEndpoints.CurseForgeApi ? "mods/search" : "v1/mods/search";
        return new Uri(root, path + "?" + string.Join('&', query));
    }

    private static async Task<CommunityProviderSearchPage> RequestAsync(HttpClient http, Uri uri, string? key, CommunityResourceType requestType, CancellationToken cancellationToken)
    {
        using var document = await GetJsonAsync(http, uri, key, cancellationToken);
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("CurseForge 搜索响应缺少 data 数组。");
        var projects = new List<CommunityProject>();
        foreach (var item in data.EnumerateArray())
        {
            var id = Int(item, "id");
            var title = Str(item, "name");
            if (id is null || title is null) continue;
            var categories = item.TryGetProperty("categories", out var categoryArray) && categoryArray.ValueKind == JsonValueKind.Array
                ? categoryArray.EnumerateArray().Select(category => Int(category, "id")?.ToString()).Where(value => value is not null).Cast<string>().ToArray() : [];
            var loaders = new List<string>();
            var versions = new List<string>();
            if (item.TryGetProperty("latestFilesIndexes", out var indexes) && indexes.ValueKind == JsonValueKind.Array)
                foreach (var index in indexes.EnumerateArray())
                {
                    if (Str(index, "gameVersion") is { } version) versions.Add(version);
                    if (Int(index, "modLoader") is { } loader && LoaderName(loader) is { } name) loaders.Add(name);
                }
            var icon = item.TryGetProperty("logo", out var logo) ? Str(logo, "thumbnailUrl") : null;
            var author = item.TryGetProperty("authors", out var authorArray) && authorArray.ValueKind == JsonValueKind.Array
                ? authorArray.EnumerateArray().Select(authorItem => Str(authorItem, "name")).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                : null;
            var slug = Str(item, "slug") ?? title;
            projects.Add(new CommunityProject("curseforge", id.Value.ToString(), requestType,
                Slug: slug, Title: title, TranslatedTitle: null, Author: author ?? "未知作者",
                Description: Str(item, "summary"), IconUrl: icon, DownloadCount: Long(item, "downloadCount"),
                UpdatedAt: Date(item, "dateModified"), Categories: categories,
                GameVersions: versions.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), Loaders: loaders.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
        }
        var total = document.RootElement.TryGetProperty("pagination", out var pagination) ? Int(pagination, "totalCount") ?? projects.Count : projects.Count;
        return new CommunityProviderSearchPage(projects, total);
    }

    private async Task<JsonDocument> GetJsonWithFallbackAsync(string relative, string? key, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            try { return await GetJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeApi, relative), key, cancellationToken); }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidDataException)
            {
                return await GetJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeMirror, "v1/" + relative), null, cancellationToken);
            }
        }
        return await GetJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeMirror, "v1/" + relative), null, cancellationToken);
    }

    private async Task<JsonDocument> PostJsonWithFallbackAsync(string relative, string jsonBody, string? key, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            try { return await PostJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeApi, relative), jsonBody, key, cancellationToken); }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidDataException)
            {
                return await PostJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeMirror, "v1/" + relative), jsonBody, null, cancellationToken);
            }
        }
        return await PostJsonAsync(_http, new Uri(DownloadEndpoints.CurseForgeMirror, "v1/" + relative), jsonBody, null, cancellationToken);
    }

    private static (int ModId, int FileId, string FileName, string? DownloadUrl, long? Size, string? Sha1, string? Md5)? ParseFileItem(JsonElement item)
    {
        var id = Int(item, "id");
        var fileName = Str(item, "fileName");
        if (id is null || string.IsNullOrWhiteSpace(fileName)) return null;
        var modId = Int(item, "modId") ?? 0;
        var url = Str(item, "downloadUrl");
        string? sha1 = null;
        string? md5 = null;
        if (item.TryGetProperty("hashes", out var hashArray) && hashArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var hash in hashArray.EnumerateArray())
            {
                if (Str(hash, "value") is not { } value) continue;
                var algo = Int(hash, "algo");
                if (algo == 1) sha1 ??= value;
                else if (algo == 2) md5 ??= value;
            }
        }
        return (modId, id.Value, fileName, url, Long(item, "fileLength"), sha1, md5);
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient http, Uri uri, string? key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (!string.IsNullOrWhiteSpace(key)) request.Headers.TryAddWithoutValidation("x-api-key", key);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode is >= HttpStatusCode.MovedPermanently and < HttpStatusCode.TemporaryRedirect)
            throw new HttpRequestException("CurseForge 目录禁止重定向，已停止请求以保护 API Key。");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 48 }, cancellationToken);
    }

    private static async Task<JsonDocument> PostJsonAsync(HttpClient http, Uri uri, string jsonBody, string? key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(key)) request.Headers.TryAddWithoutValidation("x-api-key", key);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode is >= HttpStatusCode.MovedPermanently and < HttpStatusCode.TemporaryRedirect)
            throw new HttpRequestException("CurseForge 目录禁止重定向，已停止请求以保护 API Key。");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 48 }, cancellationToken);
    }

    private static int? LoaderType(string? loader) => loader?.ToLowerInvariant() switch { "forge" => 1, "liteloader" => 3, "fabric" => 4, "quilt" => 5, "neoforge" => 6, _ => null };
    private static string? LoaderName(int? value) => value switch { 1 => "forge", 3 => "liteloader", 4 => "fabric", 5 => "quilt", 6 => "neoforge", _ => null };
    private static string? Str(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int? Int(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;
    private static long Long(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
    private static DateTimeOffset Date(JsonElement item, string name) => DateTimeOffset.TryParse(Str(item, name), out var date) ? date : DateTimeOffset.MinValue;
    private static string[] Strings(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.String).Select(entry => entry.GetString()!).ToArray() : [];
    private static IEnumerable<int> Ints(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(entry => entry.TryGetInt32(out var number) ? number : 0) : [];
}
