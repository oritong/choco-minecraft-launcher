/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChocoMochaLauncher.Services.Launch;

public enum HmclComponentType
{
    Game,
    LegacyFabric,
    LegacyFabricApi,
    Fabric,
    FabricApi,
    Forge,
    Cleanroom,
    NeoForge,
    LiteLoader,
    OptiFine,
    Quilt,
    QuiltApi
}

/// <summary>
/// Port of HMCL's <c>GameComponentAnalyzer</c> and <c>GameComponentType</c>.
/// </summary>
public sealed partial class HmclGameComponentAnalyzer
{
    public const string VanillaMain = "net.minecraft.client.main.Main";
    public const string LaunchWrapperMain = "net.minecraft.launchwrapper.Launch";
    public const string ModLauncherMain = "cpw.mods.modlauncher.Launcher";
    public const string BootstrapLauncherMain = "cpw.mods.bootstraplauncher.BootstrapLauncher";
    public const string ForgeBootstrapMain = "net.minecraftforge.bootstrap.ForgeBootstrap";
    public const string NeoForgeBootstrapMain = "net.neoforged.fml.startup.Client";

    public static readonly IReadOnlyList<string> ForgeTweakers =
    [
        "net.minecraftforge.legacy._1_5_2.LibraryFixerTweaker",
        "cpw.mods.fml.common.launcher.FMLTweaker",
        "net.minecraftforge.fml.common.launcher.FMLTweaker"
    ];

    public static readonly IReadOnlyList<string> OptiFineTweakers =
    [
        "optifine.OptiFineTweaker",
        "optifine.OptiFineForgeTweaker"
    ];

    public const string LiteLoaderTweaker = "com.mumfrey.liteloader.launch.LiteLoaderTweaker";

    private static readonly HashSet<string> ForgeArtifacts = new(StringComparer.Ordinal) { "forge", "fmlloader", "minecraftforge" };
    private static readonly HashSet<string> OptiFineGroups = new(StringComparer.Ordinal) { "net.optifine", "optifine" };

    private static readonly Dictionary<string, HmclComponentType> PatchIdMap = new(StringComparer.Ordinal)
    {
        ["game"] = HmclComponentType.Game,
        ["legacyfabric"] = HmclComponentType.LegacyFabric,
        ["legacyfabric-api"] = HmclComponentType.LegacyFabricApi,
        ["fabric"] = HmclComponentType.Fabric,
        ["fabric-api"] = HmclComponentType.FabricApi,
        ["forge"] = HmclComponentType.Forge,
        ["cleanroom"] = HmclComponentType.Cleanroom,
        ["neoforge"] = HmclComponentType.NeoForge,
        ["liteloader"] = HmclComponentType.LiteLoader,
        ["optifine"] = HmclComponentType.OptiFine,
        ["quilt"] = HmclComponentType.Quilt,
        ["quilt-api"] = HmclComponentType.QuiltApi
    };

    private static readonly HmclComponentType[] AllTypes = Enum.GetValues<HmclComponentType>();

    private readonly HmclInstanceManifest _manifest;
    private readonly Dictionary<HmclComponentType, string?> _components;
    public string? BootstrapVersion { get; }

    private HmclGameComponentAnalyzer(
        HmclInstanceManifest manifest,
        Dictionary<HmclComponentType, string?> components,
        string? bootstrapVersion)
    {
        _manifest = manifest;
        _components = components;
        BootstrapVersion = bootstrapVersion;
    }

    public static HmclGameComponentAnalyzer Analyze(HmclInstanceManifest manifest, string? gameVersion = null) =>
        Analyze(manifest, manifest, gameVersion);

    public static HmclGameComponentAnalyzer Analyze(
        HmclInstanceManifest standaloneManifest,
        HmclInstanceManifest launchManifest,
        string? gameVersion)
    {
        var components = new Dictionary<HmclComponentType, string?>();
        string? bootstrapVersion = null;

        if (!string.IsNullOrWhiteSpace(gameVersion))
            components[HmclComponentType.Game] = gameVersion;

        foreach (var patch in standaloneManifest.EffectivePatches)
        {
            if (patch.IsHidden || string.IsNullOrWhiteSpace(patch.Id)) continue;
            if (PatchIdMap.TryGetValue(patch.Id, out var type))
                components[type] = patch.Version;
        }

        var rawLibraries = launchManifest.EffectiveLibraries;
        foreach (var library in rawLibraries)
        {
            foreach (var type in AllTypes)
            {
                if (components.ContainsKey(type)) continue;
                if (MatchLibrary(type, library, rawLibraries))
                {
                    components[type] = ExtractComponentVersion(type, standaloneManifest, launchManifest, library.Version);
                    break;
                }
            }

            if (bootstrapVersion is null && library.Is("cpw.mods", "bootstraplauncher"))
                bootstrapVersion = library.Version;
        }

        return new HmclGameComponentAnalyzer(standaloneManifest, components, bootstrapVersion);
    }

    public bool Has(HmclComponentType type) => _components.ContainsKey(type);

    public string? GetVersion(HmclComponentType type) =>
        _components.TryGetValue(type, out var v) ? v : null;

    public bool HasForgeModLauncher() =>
        string.Equals(_manifest.MainClass, ModLauncherMain, StringComparison.Ordinal)
        || _manifest.EffectivePatches.Any(p => string.Equals(p.MainClass, ModLauncherMain, StringComparison.Ordinal));

    public IEnumerable<string> GetModLoaderEnvVarNames()
    {
        if (Has(HmclComponentType.Forge)) yield return "INST_FORGE";
        if (Has(HmclComponentType.Cleanroom)) yield return "INST_CLEANROOM";
        if (Has(HmclComponentType.NeoForge)) yield return "INST_NEOFORGE";
        if (Has(HmclComponentType.Fabric)) yield return "INST_FABRIC";
        if (Has(HmclComponentType.Quilt)) yield return "INST_QUILT";
        if (Has(HmclComponentType.LiteLoader)) yield return "INST_LITELOADER";
        if (Has(HmclComponentType.LegacyFabric)) yield return "INST_LEGACYFABRIC";
        if (Has(HmclComponentType.OptiFine)) yield return "INST_OPTIFINE";
    }

    private static bool MatchLibrary(HmclComponentType type, HmclLibrary library, IReadOnlyList<HmclLibrary> all) => type switch
    {
        HmclComponentType.Game => false,
        HmclComponentType.LegacyFabric => library.Is("net.fabricmc", "fabric-loader")
            && all.Any(l => string.Equals(l.GroupId, "net.legacyfabric", StringComparison.Ordinal)),
        HmclComponentType.LegacyFabricApi => library.Is("net.legacyfabric", "legacyfabric-api"),
        HmclComponentType.Fabric => library.Is("net.fabricmc", "fabric-loader")
            && all.All(l => !string.Equals(l.GroupId, "net.legacyfabric", StringComparison.Ordinal)),
        HmclComponentType.FabricApi => library.Is("net.fabricmc", "fabric-api"),
        HmclComponentType.Forge => string.Equals(library.GroupId, "net.minecraftforge", StringComparison.Ordinal)
            && ForgeArtifacts.Contains(library.ArtifactId)
            && all.All(l => !IsNeoForgeLibrary(l)),
        HmclComponentType.Cleanroom => library.Is("com.cleanroommc", "cleanroom"),
        HmclComponentType.NeoForge => IsNeoForgeLibrary(library),
        HmclComponentType.LiteLoader => library.Is("com.mumfrey", "liteloader"),
        HmclComponentType.OptiFine => OptiFineGroups.Contains(library.GroupId)
            && !library.ArtifactId.Contains("launchwrapper", StringComparison.Ordinal),
        HmclComponentType.Quilt => library.Is("org.quiltmc", "quilt-loader"),
        HmclComponentType.QuiltApi => library.Is("org.quiltmc", "quilt-api"),
        _ => false
    };

    private static bool IsNeoForgeLibrary(HmclLibrary library) =>
        string.Equals(library.GroupId, "net.neoforged.fancymodloader", StringComparison.Ordinal)
        && (string.Equals(library.ArtifactId, "core", StringComparison.Ordinal)
            || string.Equals(library.ArtifactId, "loader", StringComparison.Ordinal));

    private static string? ExtractComponentVersion(
        HmclComponentType type,
        HmclInstanceManifest standalone,
        HmclInstanceManifest launch,
        string libraryVersion)
    {
        if (type == HmclComponentType.Forge)
        {
            var m = ForgeVersionRegex().Match(libraryVersion);
            return m.Success ? m.Groups["forge"].Value : libraryVersion;
        }
        if (type == HmclComponentType.NeoForge)
        {
            var fromArgs = ScanFmlVersion(launch.Arguments) ?? ScanFmlVersion(standalone.Arguments);
            if (fromArgs is not null) return fromArgs;
            foreach (var patch in standalone.EffectivePatches)
            {
                fromArgs = ScanFmlVersion(patch.Arguments);
                if (fromArgs is not null) return fromArgs;
            }
            var m = ForgeVersionRegex().Match(libraryVersion);
            return m.Success ? m.Groups["forge"].Value : libraryVersion;
        }
        return libraryVersion;
    }

    private static string? ScanFmlVersion(HmclArguments? arguments)
    {
        var game = arguments?.Game;
        if (game is null) return null;
        for (var i = 0; i < game.Count - 1; i++)
        {
            if (game[i] is HmclStringArgument key
                && (key.Value == "--fml.neoForgeVersion" || key.Value == "--fml.forgeVersion"))
            {
                return game[i + 1] is HmclStringArgument val ? val.Value : null;
            }
        }
        return null;
    }

    [GeneratedRegex(@"^([0-9.]+)-(?<forge>[0-9.]+)(-([0-9.]+))?$")]
    private static partial Regex ForgeVersionRegex();
}

/// <summary>
/// Port of HMCL's <c>org.jackhuang.hmcl.game.GameVersion</c> JAR version detection.
/// </summary>
public static class HmclGameVersionDetector
{
    private static readonly Dictionary<string, string> KnownHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a9add3b4aca10f190fec4dd460ccb4f0f9115d5f"] = "2.0_blue",
        ["8da6087efaed9e2397d76e74dd558337cc47538f"] = "2.0_red",
        ["ab9e35004d8dfa8f87419876cd9e0c0df9d2d949"] = "2.0_purple",
        ["4df7880d26414b400640f0b8e54344df2b66c51a"] = "1.0.0-rc1",
        ["9e04e60eef3fb4657b406dcb3ad5e3a675ecf6af"] = "1.0.0-rc2-1",
        ["6a6b67d34149afc47cf9608b3967582639097df9"] = "1.0.0-rc2-2",
        ["6e54fbe19b7797f3e3a2cb9feb5da41a40926db8"] = "1.0.0-rc2-3",
        ["fe189e91a3e7166d46fad8ce53ba0ce34b4c5f97"] = "a1.0.5",
        ["73f569bf5556580979606049204835ae1a54f04d"] = "a1.0.5_01",
        ["e5838277b3bb193e58408713f1fc6e005c5f3c0c"] = "a1.0.4",
        ["31e9736457ef3e0bfea69c720137a1bd8ba7caae"] = "a1.0.3",
        ["4f9ce27cfc6394af533fde11a90b6a233dd908bf"] = "a1.0.2_02",
        ["7457e763ad81eee1e63628d628647f53806dab7c"] = "a1.0.2_01",
        ["02c57723da508aab36455782904bfd6e3e1023e6"] = "a1.0.1_01",
        ["54622801f5ef1bcc1549a842c5b04cb5d5583005"] = "c0.30_01c",
        ["6323bd14ed7f83852e17ebc8ec418e55c97ddfe4"] = "rd-161348",
        ["b100be8097195b6c9112046dc6a80d326c8df839"] = "rd-160052",
        ["12dace5a458617d3f90337a7ebde86c0593a6899"] = "rd-132328",
        ["393e8d4b4d708587e2accd7c5221db65365e1075"] = "rd-132211"
    };

    public static string? Detect(string? jarPath)
    {
        if (string.IsNullOrWhiteSpace(jarPath) || !File.Exists(jarPath)) return null;
        try
        {
            using var archive = ZipFile.OpenRead(jarPath);
            var versionEntry = archive.GetEntry("version.json");
            if (versionEntry is not null)
            {
                using var stream = versionEntry.Open();
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("id", out var idEl)
                    && idEl.ValueKind == JsonValueKind.String)
                {
                    var id = idEl.GetString();
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        var slash = id.IndexOf(" / ", StringComparison.Ordinal);
                        return slash >= 0 ? id[..slash] : id;
                    }
                }
            }

            var mcEntry = archive.GetEntry("net/minecraft/client/Minecraft.class");
            if (mcEntry is not null && mcEntry.Length is > 16 and < 2_000_000)
            {
                var bytes = ReadEntryBytes(mcEntry);
                foreach (var s in ExtractConstantPoolStrings(bytes))
                {
                    const string prefix = "Minecraft Minecraft ";
                    if (s.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        var v = s[prefix.Length..];
                        if (v is "RC1" or "RC2") break;
                        if (v == "2.0") return LookupKnownHash(jarPath) ?? v;
                        if (v.StartsWith("Beta ", StringComparison.Ordinal)) return "b" + v["Beta ".Length..];
                        if (v.StartsWith("Alpha v", StringComparison.Ordinal)) return "a" + v["Alpha v".Length..];
                        return v;
                    }
                }
            }

            var serverEntry = archive.GetEntry("net/minecraft/server/MinecraftServer.class");
            if (serverEntry is not null && serverEntry.Length is > 16 and < 2_000_000)
            {
                var strings = ExtractConstantPoolStrings(ReadEntryBytes(serverEntry));
                var idx = strings.FindIndex(s => s.StartsWith("Can't keep up!", StringComparison.Ordinal));
                for (var i = idx - 1; i >= 0; i--)
                {
                    if (strings[i].Any(char.IsDigit)) return strings[i];
                }
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }

        return LookupKnownHash(jarPath);
    }

    private static string? LookupKnownHash(string jarPath)
    {
        try
        {
            using var stream = File.OpenRead(jarPath);
            var hex = Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
            return KnownHashes.TryGetValue(hex, out var version) ? version : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[] ReadEntryBytes(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static List<string> ExtractConstantPoolStrings(ReadOnlySpan<byte> data)
    {
        if (data.Length < 10 || BinaryPrimitives.ReadUInt32BigEndian(data) != 0xCAFEBABE)
            return [];
        var count = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(8, 2));
        var utf8 = new Dictionary<int, string>();
        var stringIndices = new List<int>();
        var pos = 10;

        for (var i = 1; i < count && pos < data.Length; i++)
        {
            var tag = data[pos++];
            switch (tag)
            {
                case 1: // CONSTANT_Utf8
                    if (pos + 2 > data.Length) return [];
                    var len = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2));
                    pos += 2;
                    if (pos + len > data.Length) return [];
                    utf8[i] = Encoding.UTF8.GetString(data.Slice(pos, len));
                    pos += len;
                    break;
                case 3:
                case 4:
                case 9:
                case 10:
                case 11:
                case 12:
                case 17:
                case 18:
                    pos += 4;
                    break;
                case 5:
                case 6:
                    pos += 8;
                    i++; // double-slot entry
                    break;
                case 8: // CONSTANT_String
                    if (pos + 2 > data.Length) return [];
                    stringIndices.Add(BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2)));
                    pos += 2;
                    break;
                case 7:
                case 16:
                case 19:
                case 20:
                    pos += 2;
                    break;
                case 15:
                    pos += 3;
                    break;
                default:
                    return [];
            }
        }

        var result = new List<string>(stringIndices.Count);
        foreach (var index in stringIndices)
        {
            if (utf8.TryGetValue(index, out var value)) result.Add(value);
        }
        return result;
    }
}
