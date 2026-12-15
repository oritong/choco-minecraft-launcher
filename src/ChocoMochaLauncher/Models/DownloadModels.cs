namespace ChocoMochaLauncher.Models;

public enum DownloadPolicy
{
    PreferMirror,
    OfficialWithMirrorFallback,
    PreferOfficial
}

public enum DownloadCategory
{
    Files,
    VersionMetadata,
    CommunityMetadata
}

public enum DownloadTaskState
{
    Queued,
    Resolving,
    Downloading,
    Verifying,
    Extracting,
    Installing,
    Committing,
    Paused,
    Completed,
    Failed,
    Canceled
}

public sealed class LauncherDownloadSettings
{
    public int SchemaVersion { get; set; } = 1;
    public DownloadPolicy FileSource { get; set; } = DownloadPolicy.OfficialWithMirrorFallback;
    public DownloadPolicy VersionSource { get; set; } = DownloadPolicy.OfficialWithMirrorFallback;
    public DownloadPolicy CommunitySource { get; set; } = DownloadPolicy.OfficialWithMirrorFallback;
    public int FileNameFormat { get; set; } = 1;
    public string? ProtectedCurseForgeApiKey { get; set; }

    public static LauncherDownloadSettings Defaults() => new();
}

public sealed record PersistedDownloadSpec(
    string Kind,
    CommunityResourceType ResourceType,
    CommunityFile File,
    string Destination,
    string? DisplayTitle = null,
    string? WorldName = null);

public sealed record DownloadTaskSnapshot(
    Guid Id,
    string Title,
    DownloadTaskState State,
    long BytesReceived,
    long? TotalBytes,
    string? Source,
    string? Error,
    DateTimeOffset UpdatedAt,
    double BytesPerSecond = 0,
    TimeSpan? EstimatedRemaining = null,
    DateTimeOffset? CreatedAt = null);

public sealed record MinecraftVersionEntry(
    string Id,
    string Type,
    DateTimeOffset ReleaseTime,
    Uri Url,
    string? Sha1,
    bool IsInstalled);

public sealed record LoaderVersionEntry(
    string Loader,
    string Version,
    bool Stable,
    string MinecraftVersion,
    DateTimeOffset? ReleaseTime = null,
    bool Recommended = false,
    string? InstallerUri = null,
    string? Variant = null)
{
    public override string ToString() => Version;
}

public sealed record InstallResult(string VersionId, string Directory, bool ReusedExisting, string? Warning = null);

public enum CommunityResourceType
{
    Mod,
    Modpack,
    ResourcePack,
    ShaderPack,
    DataPack
}

[Flags]
public enum CommunitySource
{
    None = 0,
    CurseForge = 1,
    Modrinth = 2,
    All = CurseForge | Modrinth
}

public enum CommunitySort
{
    Relevance,
    Downloads,
    Updated,
    Name
}

public sealed record CommunityCategory(string Key, string DisplayName, int? CurseForgeId, string? ModrinthTag)
{
    public override string ToString() => DisplayName;
}
public sealed record CommunitySourceError(CommunitySource Source, string Message);
public sealed record CommunitySearchRequest(
    CommunityResourceType Type,
    string? Query,
    string? MinecraftVersion,
    string? Loader,
    string? CategoryKey,
    CommunitySource Sources,
    CommunitySort Sort,
    int Offset,
    int Limit);

public sealed record CommunityProjectCard(
    string StableKey,
    CommunityResourceType Type,
    string Title,
    string? TranslatedTitle,
    string? Description,
    string? IconUrl,
    string? Author,
    IReadOnlyList<string> CategoryLabels,
    IReadOnlyList<string> Loaders,
    IReadOnlyList<string> GameVersions,
    long DownloadCount,
    DateTimeOffset UpdatedAt,
    CommunitySource Sources,
    IReadOnlyDictionary<CommunitySource, string> ProviderProjectIds,
    IReadOnlyDictionary<CommunitySource, string> ProviderSlugs);

public sealed record CommunitySearchPage(
    IReadOnlyList<CommunityProjectCard> Projects,
    int TotalHits,
    IReadOnlyDictionary<CommunitySource, int> SourceTotals,
    IReadOnlyList<CommunitySourceError> Errors,
    bool CanLoadMore);

public sealed record CommunityProviderSearchPage(IReadOnlyList<CommunityProject> Projects, int TotalHits);

public sealed record HashValue(string Algorithm, string Value);

public sealed record CommunityProject(
    string ProviderId,
    string ProjectId,
    CommunityResourceType Type,
    string Slug,
    string Title,
    string? TranslatedTitle,
    string Author,
    string? Description,
    string? IconUrl,
    long DownloadCount,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Loaders);

public sealed record CommunityFile(
    string ProviderId,
    string ProjectId,
    string FileId,
    string DisplayName,
    string FileName,
    string DownloadUrl,
    string? MirrorUrl,
    long Size,
    IReadOnlyList<HashValue> Hashes,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Loaders,
    string ReleaseType,
    DateTimeOffset PublishedAt,
    bool IsPrimary);
