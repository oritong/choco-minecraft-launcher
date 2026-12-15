using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>Known first-party and mirror endpoints used by download providers.</summary>
public static class DownloadEndpoints
{
    public static readonly Uri MojangVersionManifest = new("https://launchermeta.mojang.com/mc/game/version_manifest.json");
    public static readonly Uri BmclVersionManifest = new("https://bmclapi2.bangbang93.com/mc/game/version_manifest.json");
    public static readonly Uri MojangAssets = new("https://resources.download.minecraft.net/");
    public static readonly Uri BmclAssets = new("https://bmclapi2.bangbang93.com/assets/");
    public static readonly Uri MojangLibraries = new("https://libraries.minecraft.net/");
    public static readonly Uri BmclLibraries = new("https://bmclapi2.bangbang93.com/maven/");
    public static readonly Uri FabricMeta = new("https://meta.fabricmc.net/v2/");
    public static readonly Uri BmclFabricMeta = new("https://bmclapi2.bangbang93.com/fabric-meta/v2/");
    public static readonly Uri QuiltMeta = new("https://meta.quiltmc.org/v3/");
    public static readonly Uri ForgeMaven = new("https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml");
    public static readonly Uri ForgePromotions = new("https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json");
    public static readonly Uri NeoForgeVersions = new("https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/neoforge");
    public static readonly Uri NeoForgeLegacyVersions = new("https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/forge");
    public static readonly Uri LiteLoaderVersions = new("https://dl.liteloader.com/versions/versions.json");
    public static readonly Uri OptiFineVersions = new("https://bmclapi2.bangbang93.com/optifine/");
    public static readonly Uri ModrinthApi = new("https://api.modrinth.com/v2/");
    public static readonly Uri ModrinthMirror = new("https://mod.mcimirror.top/modrinth/");
    public static readonly Uri CurseForgeApi = new("https://api.curseforge.com/v1/");
    public static readonly Uri CurseForgeMirror = new("https://mod.mcimirror.top/curseforge/");
    // CurseForge API responses usually return ForgeCDN URLs. Both mediafilez
    // and the MCIM /files proxy serve the same file path as additional candidates.
    public static readonly Uri ForgeCdn = new("https://edge.forgecdn.net/");
    public static readonly Uri ForgeCdnMirror = new("https://mediafilez.forgecdn.net/");
    public static readonly Uri CurseForgeFileMirror = new("https://mod.mcimirror.top/");

    public static IReadOnlyList<Uri> Candidates(Uri official, DownloadCategory category, DownloadPolicy policy)
    {
        if (category == DownloadCategory.Files && IsCurseForgeFileUri(official))
            return CurseForgeFileCandidates(official, policy);

        var mirror = GetMirror(official, category);
        if (mirror is null || policy == DownloadPolicy.PreferOfficial) return [official];
        return policy == DownloadPolicy.PreferMirror ? [mirror, official] : [official, mirror];
    }

    public static bool IsCurseForgeFileUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && uri.AbsolutePath.StartsWith("/files/", StringComparison.OrdinalIgnoreCase)
        && (uri.Host.Equals(ForgeCdn.Host, StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals(ForgeCdnMirror.Host, StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("media.forgecdn.net", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals(CurseForgeFileMirror.Host, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<Uri> CurseForgeFileCandidates(Uri official, DownloadPolicy policy)
    {
        if (policy == DownloadPolicy.PreferOfficial) return [official];

        var mediaFilez = WithHost(official, ForgeCdnMirror.Host);
        var proxy = WithHost(official, CurseForgeFileMirror.Host);
        var edge = WithHost(official, ForgeCdn.Host);
        var ordered = policy == DownloadPolicy.PreferMirror
            ? new[] { mediaFilez, proxy, official, edge }
            : new[] { official, mediaFilez, proxy, edge };
        return ordered.DistinctBy(uri => uri.AbsoluteUri, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Uri WithHost(Uri uri, string host) => new UriBuilder(uri) { Host = host }.Uri;

    public static Uri? GetMirror(Uri official, DownloadCategory category)
    {
        if (official == MojangVersionManifest && category == DownloadCategory.VersionMetadata) return BmclVersionManifest;
        // BMCL mirrors Maven and asset paths by preserving their relative path.
        // Version detail manifests are content-addressed by Mojang and do not have
        // a stable mirror URL, so they intentionally remain official-only here.
        if (SameHost(official, MojangAssets) && category == DownloadCategory.Files)
            return Join(BmclAssets, RelativePath(official, MojangAssets));
        if (SameHost(official, MojangLibraries) && category == DownloadCategory.Files)
            return Join(BmclLibraries, RelativePath(official, MojangLibraries));
        if (SameHost(official, FabricMeta) && category == DownloadCategory.VersionMetadata)
            return Join(BmclFabricMeta, RelativePath(official, FabricMeta));
        if (SameHost(official, ModrinthApi) && category == DownloadCategory.CommunityMetadata)
            return Join(ModrinthMirror, RelativePath(official, ModrinthApi));
        if (SameHost(official, CurseForgeApi) && category == DownloadCategory.CommunityMetadata)
            return Join(CurseForgeMirror, RelativePath(official, CurseForgeApi));
        if (SameHost(official, ForgeCdn) && category == DownloadCategory.Files)
            return Join(ForgeCdnMirror, RelativePath(official, ForgeCdn));
        return null;
    }

    private static Uri Join(Uri root, string relative) => new(root, relative);
    private static bool SameHost(Uri candidate, Uri root) => candidate.Host.Equals(root.Host, StringComparison.OrdinalIgnoreCase);
    private static string RelativePath(Uri candidate, Uri root) => candidate.PathAndQuery.TrimStart('/');
}
