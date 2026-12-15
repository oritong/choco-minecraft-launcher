using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed record ParsedVersionMetadata(
    string? MinecraftVersion,
    string Loader,
    string? LoaderVersion,
    string? OptiFineVersion,
    InstanceVersionKind VersionKind);

public static partial class VersionMetadataParser
{
    private const int MaxParentDepth = 4;
    private const long MaxJsonBytes = 4 * 1024 * 1024;
    private static readonly HashSet<string> AprilFoolsIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "15w14a", "1.rv-pre1", "3d shareware v1.34", "20w14∞", "22w13oneblockatatime",
        "23w13a_or_b", "24w14potato", "25w14craftmine", "26w14a"
    };

    public static ParsedVersionMetadata Parse(string versionDirectory, string versionFolderName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var currentPath = Path.Combine(versionDirectory, versionFolderName + ".json");
        var roots = new List<JsonElement> { ReadRoot(currentPath) };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { versionFolderName };
        var versionsRoot = Directory.GetParent(versionDirectory)?.FullName;

        for (var depth = 0; depth < MaxParentDepth; depth++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parentName = String(roots[^1], "inheritsFrom");
            if (string.IsNullOrWhiteSpace(parentName) || versionsRoot is null || !seen.Add(parentName)) break;
            var parentPath = Path.Combine(versionsRoot, parentName, parentName + ".json");
            try { roots.Add(ReadRoot(parentPath)); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or PathTooLongException)
            { break; }
        }

        var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var libraries = new List<string>();
        var patches = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            foreach (var pair in ReadGameArguments(root)) arguments.TryAdd(pair.Key, pair.Value);
            foreach (var coordinate in ReadLibraries(root))
                if (!libraries.Contains(coordinate, StringComparer.OrdinalIgnoreCase)) libraries.Add(coordinate);
            foreach (var patch in ReadPatches(root)) patches.TryAdd(patch.Key, patch.Value);
        }

        var minecraft = FirstValid(roots.Select(root => String(root, "clientVersion")))
            ?? FirstValid(patches.TryGetValue("game", out var gamePatch) ? [gamePatch] : [])
            ?? FirstValid(arguments.TryGetValue("--fml.mcVersion", out var mcArg) ? [mcArg] : []);

        if (minecraft is null)
        {
            foreach (var root in roots)
            {
                var jar = String(root, "jar");
                var inherited = String(root, "inheritsFrom");
                if (LooksLikeMinecraftVersion(jar)) { minecraft = jar; break; }
                if (LooksLikeMinecraftVersion(inherited)) { minecraft = inherited; break; }
            }
        }
        minecraft ??= FirstValid(libraries.Select(TryMinecraftVersionFromCoordinate));
        minecraft ??= FirstValid(roots.Select(TryMinecraftVersionFromClientUrl));
        minecraft ??= FirstValid(roots.Select(root => String(root, "id")));
        minecraft ??= FirstPackPrefixedVersion(roots.Select(root => String(root, "id")));

        var loaderInfo = DetectLoader(roots, libraries, arguments, patches);
        return new ParsedVersionMetadata(minecraft, loaderInfo.Loader, loaderInfo.Version,
            loaderInfo.OptiFineVersion, Classify(roots[0], minecraft));
    }

    private static JsonElement ReadRoot(string path)
    {
        if (new FileInfo(path).Length > MaxJsonBytes) throw new InvalidDataException("版本 JSON 过大");
        using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { MaxDepth = 64 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("版本 JSON 根节点必须是对象。");
        return document.RootElement.Clone();
    }

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static Dictionary<string, string> ReadGameArguments(JsonElement root)
    {
        IEnumerable<JsonElement> values = [];
        if (root.TryGetProperty("arguments", out var arguments))
        {
            if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("game", out var game) && game.ValueKind == JsonValueKind.Array)
                values = game.EnumerateArray();
            else if (arguments.ValueKind == JsonValueKind.Array) values = arguments.EnumerateArray();
        }
        var flattened = new List<string>();
        foreach (var value in values) FlattenArgumentValue(value, flattened);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < flattened.Count - 1; index++)
        {
            var key = flattened[index];
            if (!key.StartsWith("--", StringComparison.Ordinal)) continue;
            result.TryAdd(key, flattened[index + 1]);
            index++;
        }
        return result;
    }

    private static void FlattenArgumentValue(JsonElement value, List<string> output)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (!string.IsNullOrWhiteSpace(text)) output.Add(text);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray()) FlattenArgumentValue(item, output);
        }
        else if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("value", out var nested))
        {
            FlattenArgumentValue(nested, output);
        }
    }

    private static IEnumerable<string> ReadLibraries(JsonElement root)
    {
        if (!root.TryGetProperty("libraries", out var libraries) || libraries.ValueKind != JsonValueKind.Array) yield break;
        foreach (var library in libraries.EnumerateArray())
        {
            var name = String(library, "name");
            if (!string.IsNullOrWhiteSpace(name)) yield return name;
        }
    }

    private static IEnumerable<KeyValuePair<string, string>> ReadPatches(JsonElement root)
    {
        if (!root.TryGetProperty("patches", out var patches) || patches.ValueKind != JsonValueKind.Array) yield break;
        foreach (var patch in patches.EnumerateArray())
        {
            var id = String(patch, "id");
            var version = String(patch, "version");
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(version)) yield return new(id, version);
        }
    }

    private static LoaderInfo DetectLoader(IReadOnlyList<JsonElement> roots, IReadOnlyList<string> libraries,
        IReadOnlyDictionary<string, string> arguments, IReadOnlyDictionary<string, string> patches)
    {
        var neo = FindLibrary(libraries, ["net.neoforged:neoforge", "net.neoforged:forge"]);
        var neoMarker = FindLibrary(libraries, ["net.neoforged.fancymodloader:loader"]);
        var forge = FindLibrary(libraries, ["net.minecraftforge:forge", "net.minecraftforge:minecraftforge", "net.minecraftforge:fmlloader"]);
        var quilt = FindLibrary(libraries, ["org.quiltmc:quilt-loader"]);
        var fabric = FindLibrary(libraries, ["net.fabricmc:fabric-loader"]);
        var lite = FindLibrary(libraries, ["com.mumfrey:liteloader"]);
        var opti = FindLibrary(libraries, ["optifine:optifine"]);
        var idLoader = roots.Select(root => String(root, "id")).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var idNeo = IsIdLoader(idLoader, "neoforge");
        var idForge = IsIdLoader(idLoader, "forge");
        var idQuilt = IsIdLoader(idLoader, "quilt");
        var idFabric = IsIdLoader(idLoader, "fabric");
        var idLite = IsIdLoader(idLoader, "liteloader");
        var optiVersion = FindArgument(arguments, "--optifine.version")
            ?? CoordinateVersion(opti)
            ?? PatchVersion(patches, "optifine")
            ?? (HasStandaloneToken(idLoader, "optifine") ? idLoader : null);

        if (arguments.TryGetValue("--fml.neoForgeVersion", out var neoArg) || neo is not null || neoMarker is not null || idNeo || patches.ContainsKey("neoforge"))
        {
            var coordinateVersion = CoordinateVersion(neo);
            var detectedVersion = neo?.StartsWith("net.neoforged:neoforge:", StringComparison.OrdinalIgnoreCase) == true
                ? coordinateVersion
                : StripMinecraftPrefix(coordinateVersion);
            return new("NeoForge", NonEmpty(neoArg) ?? detectedVersion ?? PatchVersion(patches, "neoforge") ?? IdLoaderVersion(idLoader, "neoforge"), optiVersion);
        }
        if (arguments.TryGetValue("--fml.forgeVersion", out var forgeArg) || forge is not null || idForge || patches.ContainsKey("forge"))
            return new("Forge", NonEmpty(forgeArg) ?? StripMinecraftPrefix(CoordinateVersion(forge)) ?? PatchVersion(patches, "forge") ?? IdLoaderVersion(idLoader, "forge"), optiVersion);
        if (quilt is not null || idQuilt || patches.ContainsKey("quilt"))
            return new("Quilt", CoordinateVersion(quilt) ?? PatchVersion(patches, "quilt") ?? IdLoaderVersion(idLoader, "quilt"), optiVersion);
        if (fabric is not null || idFabric || patches.ContainsKey("fabric"))
            return new("Fabric", CoordinateVersion(fabric) ?? PatchVersion(patches, "fabric") ?? IdLoaderVersion(idLoader, "fabric"), optiVersion);
        if (lite is not null || idLite || patches.ContainsKey("liteloader"))
            return new("LiteLoader", CoordinateVersion(lite) ?? PatchVersion(patches, "liteloader") ?? IdLoaderVersion(idLoader, "liteloader"), optiVersion);
        return new("原版", null, optiVersion);
    }

    private static string? FindLibrary(IEnumerable<string> libraries, IEnumerable<string> prefixes) =>
        libraries.FirstOrDefault(value => prefixes.Any(prefix => value.StartsWith(prefix + ":", StringComparison.OrdinalIgnoreCase)));

    private static string? CoordinateVersion(string? coordinate)
    {
        if (string.IsNullOrWhiteSpace(coordinate)) return null;
        var parts = coordinate.Split(':');
        return parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2] : null;
    }

    private static string? StripMinecraftPrefix(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        var separator = version.IndexOf('-');
        return separator >= 0 && separator + 1 < version.Length ? version[(separator + 1)..] : version;
    }

    private static string? TryMinecraftVersionFromCoordinate(string coordinate)
    {
        var version = CoordinateVersion(coordinate);
        if (string.IsNullOrWhiteSpace(version)) return null;
        var match = Regex.Match(version, @"^(?<version>1\.[0-9]+(?:\.[0-9]+)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?|[0-9]{2}w[0-9]{2}[a-z])(?=$|[-_])", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["version"].Value : null;
    }

    private static string? TryMinecraftVersionFromClientUrl(JsonElement root)
    {
        if (!root.TryGetProperty("downloads", out var downloads) || downloads.ValueKind != JsonValueKind.Object
            || !downloads.TryGetProperty("client", out var client) || client.ValueKind != JsonValueKind.Object) return null;
        var url = String(client, "url");
        if (string.IsNullOrWhiteSpace(url)) return null;
        foreach (Match match in Regex.Matches(url, @"(?:^|/)(?<version>(?:1\.[0-9]+(?:\.[0-9]+)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?|[0-9]{2}w[0-9]{2}[a-z]))(?:/|$)", RegexOptions.IgnoreCase))
            if (LooksLikeMinecraftVersion(match.Groups["version"].Value)) return match.Groups["version"].Value;
        return null;
    }

    private static string? FirstPackPrefixedVersion(IEnumerable<string?> values)
    {
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            var match = Regex.Match(value, @"^(?<version>1\.[0-9]+(?:\.[0-9]+)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?|[0-9]{2}w[0-9]{2}[a-z])[ _-](?:forge|neoforge|fabric|quilt|liteloader)\b", RegexOptions.IgnoreCase);
            if (match.Success && LooksLikeMinecraftVersion(match.Groups["version"].Value)) return match.Groups["version"].Value;
        }
        return null;
    }

    private static bool LooksLikeMinecraftVersion(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (Regex.IsMatch(value, @"^(?:1\.[0-9]+(?:\.[0-9]+)?(?:(?:-| )(?:pre|rc|snapshot-?)[0-9]*)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?(?:[-_][A-Za-z0-9._-]+)?)$", RegexOptions.IgnoreCase)
         || Regex.IsMatch(value, @"^[0-9]{2}w[0-9]{2}[a-z]$", RegexOptions.IgnoreCase));

    private static string? FirstValid(IEnumerable<string?> values) => values.FirstOrDefault(LooksLikeMinecraftVersion);
    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string? FindArgument(IReadOnlyDictionary<string, string> arguments, string key) => arguments.TryGetValue(key, out var value) ? NonEmpty(value) : null;
    private static string? PatchVersion(IReadOnlyDictionary<string, string> patches, string id) => patches.TryGetValue(id, out var value) ? NonEmpty(value) : null;

    private static bool IsIdLoader(string? id, string loader) => IdLoaderVersion(id, loader) is not null;

    private static bool HasStandaloneToken(string? value, string token) =>
        !string.IsNullOrWhiteSpace(value) && Regex.IsMatch(value, $@"(?:^|[^A-Za-z0-9]){token}(?:$|[^A-Za-z0-9])", RegexOptions.IgnoreCase);

    private static string? IdLoaderVersion(string? id, string loader)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var match = Regex.Match(id, $@"^(?:1\.[0-9]+(?:\.[0-9]+)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?)[ _-]{loader}(?:[ _-])(?<version>[0-9][A-Za-z0-9._+-]*)", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["version"].Value : null;
    }

    private static InstanceVersionKind Classify(JsonElement root, string? minecraftVersion)
    {
        var type = String(root, "type") ?? string.Empty;
        var id = String(root, "id") ?? string.Empty;
        if (type.Equals("fool", StringComparison.OrdinalIgnoreCase) || AprilFoolsIds.Contains(id)) return InstanceVersionKind.AprilFools;
        var releaseText = String(root, "releaseTime");
        if (DateTimeOffset.TryParse(releaseText, out var release)
            && release.Month == 4 && release.Day == 1
            && (type.Equals("snapshot", StringComparison.OrdinalIgnoreCase) || type.Equals("fool", StringComparison.OrdinalIgnoreCase)))
            return InstanceVersionKind.AprilFools;
        if (type.Equals("old_beta", StringComparison.OrdinalIgnoreCase) || type.Equals("old_alpha", StringComparison.OrdinalIgnoreCase)
            || (DateTimeOffset.TryParse(releaseText, out release) && release.Year is >= 2000 and <= 2013))
            return InstanceVersionKind.Old;
        if (type.Equals("snapshot", StringComparison.OrdinalIgnoreCase)
            && id.StartsWith("1.", StringComparison.OrdinalIgnoreCase)
            && !Regex.IsMatch(id, @"combat|rc|experimental|pre", RegexOptions.IgnoreCase))
            return InstanceVersionKind.Release;
        if (type.Equals("snapshot", StringComparison.OrdinalIgnoreCase) || type.Equals("pending", StringComparison.OrdinalIgnoreCase)
            || (minecraftVersion is not null && Regex.IsMatch(minecraftVersion, @"(?:w\d{2}[a-z]|snapshot|rc|pre|experimental|[-])", RegexOptions.IgnoreCase)))
            return InstanceVersionKind.Snapshot;
        if (type.Equals("release", StringComparison.OrdinalIgnoreCase) || minecraftVersion is not null) return InstanceVersionKind.Release;
        return InstanceVersionKind.Unknown;
    }

    private sealed record LoaderInfo(string Loader, string? Version, string? OptiFineVersion);
}
