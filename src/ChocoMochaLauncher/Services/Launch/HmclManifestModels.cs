/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services.Launch;

public enum HmclRuleAction
{
    Allow,
    Disallow
}

public sealed record HmclOsRestriction(string? Name, string? Version, string? Arch)
{
    private static readonly string SystemOsVersion = Environment.OSVersion.Version.ToString();

    public static string CurrentArchCheckedName => RuntimeInformation.OSArchitecture switch
    {
        Architecture.X64 => "x86_64",
        Architecture.X86 => "x86",
        Architecture.Arm64 => "arm64",
        Architecture.Arm => "arm32",
        _ => "x86_64"
    };

    public static string CurrentArchBits => RuntimeInformation.OSArchitecture is Architecture.X86 or Architecture.Arm ? "32" : "64";

    public static string ParseArchName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unknown";
        return value.Trim().ToLowerInvariant() switch
        {
            "x8664" or "x86-64" or "x86_64" or "amd64" or "ia32e" or "em64t" or "x64" or "intel64" => "x86_64",
            "x8632" or "x86-32" or "x86_32" or "x86" or "i86pc" or "i386" or "i486" or "i586" or "i686" or "ia32" or "x32" => "x86",
            "arm64" or "aarch64" => "arm64",
            "arm" or "arm32" => "arm32",
            _ => "unknown"
        };
    }

    public static string ParseOsName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unknown";
        var lower = value.Trim().ToLowerInvariant();
        if (lower.Contains("win", StringComparison.Ordinal)) return "windows";
        if (lower.Contains("mac", StringComparison.Ordinal) || lower.Contains("osx", StringComparison.Ordinal) || lower.Contains("darwin", StringComparison.Ordinal)) return "macos";
        if (lower.Contains("linux", StringComparison.Ordinal) || lower.Contains("unix", StringComparison.Ordinal) || lower.Contains("freebsd", StringComparison.Ordinal)) return "linux";
        return "unknown";
    }

    public bool Allow()
    {
        if (!string.IsNullOrWhiteSpace(Name))
        {
            var parts = Name.Split('-', 3);
            if (parts.Length == 2)
            {
                var osPart = ParseOsName(parts[0]);
                var archPart = ParseArchName(parts[1]);
                if (osPart != "unknown" && archPart != "unknown")
                    return osPart == "windows" && archPart == CurrentArchCheckedName;
            }
        }

        var os = ParseOsName(Name);
        if (os != "unknown" && os != "windows") return false;

        if (!string.IsNullOrWhiteSpace(Version))
        {
            try
            {
                // Java Pattern.matcher(s).matches() matches the whole string (but also tolerate prefix patterns like ^10\.).
                var pattern = Version;
                if (!Regex.IsMatch(SystemOsVersion, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
                    return false;
            }
            catch (RegexMatchTimeoutException) { return false; }
            catch (ArgumentException) { return false; }
        }

        if (!string.IsNullOrWhiteSpace(Arch))
        {
            try
            {
                var archLower = Arch.Trim();
                var normalized = ParseArchName(archLower);
                if (normalized != "unknown")
                    return normalized == CurrentArchCheckedName;
                if (!Regex.IsMatch(CurrentArchCheckedName, $"^(?:{archLower})$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)))
                    return false;
            }
            catch (RegexMatchTimeoutException) { return false; }
            catch (ArgumentException) { return false; }
        }

        return true;
    }
}

public sealed record HmclCompatibilityRule(
    HmclRuleAction Action,
    HmclOsRestriction? Os,
    IReadOnlyDictionary<string, bool>? Features = null)
{
    public HmclRuleAction? GetAppliedAction(IReadOnlyDictionary<string, bool> supportedFeatures)
    {
        if (Os is not null && !Os.Allow()) return null;
        if (Features is not null)
        {
            foreach (var (key, expected) in Features)
            {
                if (!supportedFeatures.TryGetValue(key, out var actual) || actual != expected)
                    return null;
            }
        }
        return Action;
    }

    public static bool AppliesToCurrentEnvironment(
        IReadOnlyList<HmclCompatibilityRule>? rules,
        IReadOnlyDictionary<string, bool>? features = null)
    {
        if (rules is null || rules.Count == 0) return true;
        var featureMap = features ?? EmptyFeatures;
        var action = HmclRuleAction.Disallow;
        foreach (var rule in rules)
        {
            var applied = rule.GetAppliedAction(featureMap);
            if (applied.HasValue) action = applied.Value;
        }
        return action == HmclRuleAction.Allow;
    }

    public static bool RulesStructurallyEqual(
        IReadOnlyList<HmclCompatibilityRule>? a,
        IReadOnlyList<HmclCompatibilityRule>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return (a?.Count ?? 0) == 0 && (b?.Count ?? 0) == 0;
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Action != b[i].Action || !Equals(a[i].Os, b[i].Os)) return false;
            var fa = a[i].Features;
            var fb = b[i].Features;
            if ((fa?.Count ?? 0) != (fb?.Count ?? 0)) return false;
            if (fa is not null && fb is not null)
            {
                foreach (var (k, v) in fa)
                    if (!fb.TryGetValue(k, out var bv) || bv != v) return false;
            }
        }
        return true;
    }

    private static readonly IReadOnlyDictionary<string, bool> EmptyFeatures = new Dictionary<string, bool>();
}

public sealed record HmclExtractRules(IReadOnlyList<string> Exclude)
{
    public static readonly HmclExtractRules Empty = new([]);
    public bool ShouldExtract(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        foreach (var prefix in Exclude)
        {
            if (!string.IsNullOrEmpty(prefix) && normalized.StartsWith(prefix, StringComparison.Ordinal))
                return false;
        }
        return true;
    }
}

public sealed record HmclDownloadInfo(string? Url, string? Sha1 = null, long? Size = null, string? Path = null, string? Id = null);

public sealed record HmclLibrariesDownloadInfo(
    HmclDownloadInfo? Artifact,
    IReadOnlyDictionary<string, HmclDownloadInfo>? Classifiers);

public sealed class HmclArtifact
{
    public string Group { get; }
    public string Name { get; }
    public string Version { get; }
    public string? Classifier { get; }
    public string Extension { get; }
    public string Descriptor { get; }
    public string FileName { get; }
    public string RelativePath { get; }

    public HmclArtifact(string group, string name, string version, string? classifier = null, string? extension = null)
    {
        Group = group;
        Name = name;
        Version = version;
        Classifier = string.IsNullOrEmpty(classifier) ? null : classifier;
        Extension = string.IsNullOrEmpty(extension) ? "jar" : extension;

        var fileName = $"{Name}-{Version}";
        if (Classifier is not null) fileName += $"-{Classifier}";
        FileName = $"{fileName}.{Extension}";
        RelativePath = $"{Group.Replace('.', '/')}/{Name}/{Version}/{FileName}";

        var descriptor = $"{Group}:{Name}:{Version}";
        if (Classifier is not null) descriptor += $":{Classifier}";
        if (!string.Equals(Extension, "jar", StringComparison.Ordinal)) descriptor += $"@{Extension}";
        Descriptor = descriptor;
    }

    public HmclArtifact WithClassifier(string? classifier) => new(Group, Name, Version, classifier, Extension);

    public static bool TryParse(string? descriptor, out HmclArtifact artifact)
    {
        artifact = null!;
        if (string.IsNullOrWhiteSpace(descriptor)) return false;
        var arr = descriptor.Split(':', 4);
        if (arr.Length is not (3 or 4)) return false;
        string? ext = null;
        var last = arr.Length - 1;
        var split = arr[last].Split('@');
        if (split.Length == 2)
        {
            arr[last] = split[0];
            ext = split[1];
        }
        else if (split.Length > 2) return false;
        if (string.IsNullOrWhiteSpace(arr[0]) || string.IsNullOrWhiteSpace(arr[1]) || string.IsNullOrWhiteSpace(arr[2]))
            return false;
        artifact = new HmclArtifact(arr[0].Replace('\\', '/'), arr[1], arr[2], arr.Length >= 4 ? arr[3] : null, ext);
        return true;
    }

    public override string ToString() => Descriptor;
}

public sealed class HmclLibrary
{
    public const string DefaultLibraryUrl = "https://libraries.minecraft.net/";

    private static readonly string[] PossibleNativeDescriptors = BuildPossibleNativeDescriptors();

    private static string[] BuildPossibleNativeDescriptors()
    {
        string[] keys = ["", HmclOsRestriction.CurrentArchCheckedName, HmclOsRestriction.CurrentArchBits];
        string[] variants = ["", "native", "natives"];
        var list = new List<string>(keys.Length * variants.Length);
        foreach (var key in keys)
        {
            foreach (var variant in variants)
            {
                var s = string.IsNullOrEmpty(variant) ? "windows" : $"{variant}-windows";
                if (!string.IsNullOrEmpty(key)) s += $"-{key}";
                list.Add(s);
            }
        }
        return list.ToArray();
    }

    public HmclArtifact Artifact { get; }
    public string? Url { get; }
    public HmclLibrariesDownloadInfo? Downloads { get; }
    public IReadOnlyList<string>? Checksums { get; }
    public HmclExtractRules Extract { get; }
    public IReadOnlyDictionary<string, string>? Natives { get; }
    public IReadOnlyList<HmclCompatibilityRule>? Rules { get; }
    public string? Hint { get; }
    public string? FileNameOverride { get; }
    public int RawMetadataLength { get; }

    public HmclLibrary(
        HmclArtifact artifact,
        string? url = null,
        HmclLibrariesDownloadInfo? downloads = null,
        IReadOnlyList<string>? checksums = null,
        HmclExtractRules? extract = null,
        IReadOnlyDictionary<string, string>? natives = null,
        IReadOnlyList<HmclCompatibilityRule>? rules = null,
        string? hint = null,
        string? fileNameOverride = null,
        int rawMetadataLength = 0)
    {
        Artifact = artifact;
        Url = url;
        Downloads = downloads;
        Checksums = checksums;
        Extract = extract ?? HmclExtractRules.Empty;
        Natives = natives;
        Rules = rules;
        Hint = hint;
        FileNameOverride = fileNameOverride;
        RawMetadataLength = rawMetadataLength;
    }

    public string GroupId => Artifact.Group;
    public string ArtifactId => Artifact.Name;
    public string Version => Artifact.Version;
    public string Name => Artifact.Descriptor;
    public bool Is(string groupId, string artifactId) =>
        string.Equals(GroupId, groupId, StringComparison.Ordinal)
        && string.Equals(ArtifactId, artifactId, StringComparison.Ordinal);

    public bool AppliesToCurrentEnvironment() => HmclCompatibilityRule.AppliesToCurrentEnvironment(Rules);

    public bool IsNative
    {
        get
        {
            if (!AppliesToCurrentEnvironment()) return false;
            if (Natives is not null) return true;
            return Downloads?.Classifiers is not null
                && Downloads.Classifiers.Keys.Any(k => k.StartsWith("native", StringComparison.Ordinal));
        }
    }

    public string? Classifier
    {
        get
        {
            if (Artifact.Classifier is not null) return Artifact.Classifier;
            if (Natives is not null)
            {
                foreach (var desc in PossibleNativeDescriptors)
                {
                    if (Natives.TryGetValue(desc, out var nd) && !string.IsNullOrEmpty(nd))
                        return nd.Replace("${arch}", HmclOsRestriction.CurrentArchBits, StringComparison.Ordinal);
                }
            }
            else if (Downloads?.Classifiers is not null)
            {
                foreach (var desc in PossibleNativeDescriptors)
                {
                    if (Downloads.Classifiers.ContainsKey(desc))
                        return desc;
                }
            }
            return null;
        }
    }

    public HmclDownloadInfo? GetRawDownloadInfo()
    {
        if (Downloads is null) return null;
        if (IsNative)
        {
            var classifier = Classifier;
            return classifier is not null && Downloads.Classifiers is not null
                && Downloads.Classifiers.TryGetValue(classifier, out var info) ? info : null;
        }
        return Downloads.Artifact;
    }

    public string GetRelativePath()
    {
        var raw = GetRawDownloadInfo();
        if (!string.IsNullOrWhiteSpace(raw?.Path)) return raw.Path.Replace('\\', '/');
        return Artifact.WithClassifier(Classifier).RelativePath;
    }

    public string ResolveFilePath(string librariesDirectory, string instanceDirectory)
    {
        if (string.Equals(Hint, "local", StringComparison.Ordinal))
        {
            var localName = !string.IsNullOrWhiteSpace(FileNameOverride) ? FileNameOverride : Artifact.FileName;
            return Path.GetFullPath(Path.Combine(instanceDirectory, "libraries", localName));
        }
        var relative = GetRelativePath().Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(librariesDirectory, relative));
    }

    public bool HasExplicitDownloadUrl()
    {
        var raw = GetRawDownloadInfo();
        if (raw is not null) return !string.IsNullOrWhiteSpace(raw.Url);
        return !string.IsNullOrWhiteSpace(Url);
    }

    /// <summary>
    /// Returns true if the library declares an explicit empty URL (e.g. Forge client-srg / processor-generated artifact).
    /// </summary>
    public bool IsExplicitlyEmptyDownloadUrl()
    {
        var raw = GetRawDownloadInfo();
        return raw is not null && raw.Url is not null && string.IsNullOrWhiteSpace(raw.Url);
    }

    public HmclDownloadInfo GetEffectiveDownloadInfo()
    {
        var raw = GetRawDownloadInfo();
        var path = GetRelativePath();
        string? resolvedUrl;
        if (raw?.Url is not null)
        {
            resolvedUrl = string.IsNullOrWhiteSpace(raw.Url) ? null : raw.Url;
        }
        else
        {
            var repo = string.IsNullOrWhiteSpace(Url) ? DefaultLibraryUrl : Url;
            if (!repo.EndsWith('/')) repo += '/';
            resolvedUrl = repo + path;
        }
        return new HmclDownloadInfo(resolvedUrl, raw?.Sha1, raw?.Size, path);
    }

    public bool CoordinatesEqual(HmclLibrary other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal) && IsNative == other.IsNative;
}

public abstract partial class HmclArgument
{
    public abstract IReadOnlyList<string> Expand(
        IReadOnlyDictionary<string, string> keys,
        IReadOnlyDictionary<string, bool> features);

    protected static string Substitute(string template, IReadOnlyDictionary<string, string> keys) =>
        PlaceholderRegex().Replace(template, match =>
            keys.TryGetValue(match.Value, out var value) ? value : match.Value);

    [GeneratedRegex(@"\$\{(.*?)\}")]
    private static partial Regex PlaceholderRegex();
}

public sealed class HmclStringArgument : HmclArgument
{
    public string Value { get; }
    public HmclStringArgument(string value) => Value = value;

    public override IReadOnlyList<string> Expand(
        IReadOnlyDictionary<string, string> keys,
        IReadOnlyDictionary<string, bool> features) => [Substitute(Value, keys)];

    public override string ToString() => Value;
}

public sealed class HmclRuledArgument : HmclArgument
{
    public IReadOnlyList<HmclCompatibilityRule> Rules { get; }
    public IReadOnlyList<string> Values { get; }

    public HmclRuledArgument(IReadOnlyList<HmclCompatibilityRule> rules, IReadOnlyList<string> values)
    {
        Rules = rules;
        Values = values;
    }

    public override IReadOnlyList<string> Expand(
        IReadOnlyDictionary<string, string> keys,
        IReadOnlyDictionary<string, bool> features)
    {
        if (!HmclCompatibilityRule.AppliesToCurrentEnvironment(Rules, features))
            return [];
        var output = new List<string>(Values.Count);
        foreach (var v in Values)
        {
            if (v is not null) output.Add(Substitute(v, keys));
        }
        return output;
    }
}

public sealed record HmclArguments(
    IReadOnlyList<HmclArgument>? Game,
    IReadOnlyList<HmclArgument>? Jvm)
{
    private static readonly IReadOnlyDictionary<string, bool> EmptyFeatures = new Dictionary<string, bool>();

    public static IReadOnlyList<HmclArgument> DefaultJvmArguments { get; } =
    [
        new HmclRuledArgument([new HmclCompatibilityRule(HmclRuleAction.Allow, new HmclOsRestriction("windows", null, null))],
            ["-XX:HeapDumpPath=MojangTricksIntelDriversForPerformance_javaw.exe_minecraft.exe.heapdump"]),
        new HmclRuledArgument([new HmclCompatibilityRule(HmclRuleAction.Allow, new HmclOsRestriction("windows", @"^10\.", null))],
            ["-Dos.name=Windows 10", "-Dos.version=10.0"]),
        new HmclStringArgument("-Djava.library.path=${natives_directory}"),
        new HmclStringArgument("-Dminecraft.launcher.brand=${launcher_name}"),
        new HmclStringArgument("-Dminecraft.launcher.version=${launcher_version}"),
        new HmclStringArgument("-cp"),
        new HmclStringArgument("${classpath}")
    ];

    public static IReadOnlyList<HmclArgument> DefaultGameArguments { get; } =
    [
        new HmclRuledArgument(
            [new HmclCompatibilityRule(HmclRuleAction.Allow, null, new Dictionary<string, bool> { ["has_custom_resolution"] = true })],
            ["--width", "${resolution_width}", "--height", "${resolution_height}"])
    ];

    public static HmclArguments? Merge(HmclArguments? a, HmclArguments? b)
    {
        if (a is null) return b;
        if (b is null) return a;
        return new HmclArguments(
            a.Game is null && b.Game is null ? null : ConcatLists(a.Game, b.Game),
            a.Jvm is null && b.Jvm is null ? null : ConcatLists(a.Jvm, b.Jvm));
    }

    public static List<string> Expand(
        IEnumerable<HmclArgument> arguments,
        IReadOnlyDictionary<string, string> keys,
        IReadOnlyDictionary<string, bool>? features = null)
    {
        var map = features ?? EmptyFeatures;
        var list = new List<string>();
        foreach (var arg in arguments)
            list.AddRange(arg.Expand(keys, map));
        return list;
    }

    public static List<string> ExpandStrings(
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string> keys)
    {
        var list = new List<string>();
        foreach (var str in arguments)
            list.AddRange(new HmclStringArgument(str).Expand(keys, EmptyFeatures));
        return list;
    }

    internal static List<T> ConcatLists<T>(IReadOnlyList<T>? first, IReadOnlyList<T>? second)
    {
        var result = new List<T>((first?.Count ?? 0) + (second?.Count ?? 0));
        if (first is not null) result.AddRange(first);
        if (second is not null) result.AddRange(second);
        return result;
    }
}

public sealed record HmclGameJavaVersion(string? Component, int MajorVersion)
{
    public static int? GetMinimumJavaMajor(string? gameVersion)
    {
        if (string.IsNullOrWhiteSpace(gameVersion)) return null;
        if (HmclGameVersion.Compare(gameVersion, "26.1") >= 0) return 25;
        if (HmclGameVersion.Compare(gameVersion, "1.20.5") >= 0) return 21;
        if (HmclGameVersion.Compare(gameVersion, "1.18") >= 0) return 17;
        if (HmclGameVersion.Compare(gameVersion, "1.17") >= 0) return 16;
        if (HmclGameVersion.Compare(gameVersion, "1.13") >= 0) return 8;
        return null;
    }

    public static int GetCleanroomJavaMajor(string cleanroomVersion)
    {
        var stripped = cleanroomVersion.EndsWith("-alpha", StringComparison.OrdinalIgnoreCase)
            ? cleanroomVersion[..^"-alpha".Length]
            : cleanroomVersion;
        return HmclVersionNumber.Compare(stripped, "0.5.0") >= 0 ? 25 : 21;
    }
}

public sealed record HmclAssetIndexInfo(string Id, string? Url, string? Sha1 = null, long? Size = null, long? TotalSize = null);

public sealed record HmclInstancePatch(
    string? Id,
    string? Version,
    int? Priority,
    string? MinecraftArguments,
    HmclArguments? Arguments,
    string? MainClass,
    string? InheritsFrom,
    string? Jar,
    HmclAssetIndexInfo? AssetIndex,
    string? Assets,
    HmclGameJavaVersion? JavaVersion,
    IReadOnlyList<HmclLibrary>? Libraries,
    HmclDownloadInfo? ClientDownload,
    string? ReleaseType,
    bool IsHidden)
{
    public int EffectivePriority => Priority ?? int.MinValue;
}

public sealed record HmclInstanceManifest(
    string Id,
    string? MinecraftArguments = null,
    HmclArguments? Arguments = null,
    string? MainClass = null,
    string? InheritsFrom = null,
    string? Jar = null,
    HmclAssetIndexInfo? AssetIndex = null,
    string? Assets = null,
    HmclGameJavaVersion? JavaVersion = null,
    IReadOnlyList<HmclLibrary>? Libraries = null,
    HmclDownloadInfo? ClientDownload = null,
    string? ReleaseType = null,
    bool? Root = null,
    bool IsHidden = false,
    IReadOnlyList<HmclInstancePatch>? Patches = null)
{
    private const string DefaultIndexUrl = "https://launchermeta.mojang.com/v1/packages/";
    private const string DefaultVersionDownloadUrl = "https://s3.amazonaws.com/Minecraft.Download/versions/";

    public IReadOnlyList<HmclLibrary> EffectiveLibraries => Libraries ?? [];
    public IReadOnlyList<HmclInstancePatch> EffectivePatches => Patches ?? [];
    public bool IsRoot => Root == true;

    public HmclAssetIndexInfo GetEffectiveAssetIndex()
    {
        if (AssetIndex is not null) return AssetIndex;
        var assetsId = string.IsNullOrWhiteSpace(Assets) ? "legacy" : Assets;
        var (resolvedId, hash) = assetsId switch
        {
            "1.8" => ("1.8", "f6ad102bcaa53b1a58358f16e376d548d44933ec"),
            "14w31a" => ("14w31a", "10a2a0e75b03cfb5a7196abbdf43b54f7fa61deb"),
            "14w25a" => ("14w25a", "32ff354a3be1c4dd83027111e6d79ee4d701d2c0"),
            "1.7.4" => ("1.7.4", "545510a60f526b9aa8a38f9c0bc7a74235d21675"),
            "1.7.10" => ("1.7.10", "1863782e33ce7b584fc45b037325a1964e095d3e"),
            "1.7.3" => ("1.7.3", "f6cf726f4747128d13887010c2cbc44ba83504d9"),
            "pre-1.6" => ("pre-1.6", "3d8e55480977e32acd9844e545177e69a52f594b"),
            "legacy" => ("legacy", "770572e819335b6c0a053f8378ad88eda189fc14"),
            _ => ("legacy", "770572e819335b6c0a053f8378ad88eda189fc14")
        };
        return new HmclAssetIndexInfo(resolvedId, $"{DefaultIndexUrl}{hash}/{resolvedId}.json");
    }

    public HmclDownloadInfo GetEffectiveClientDownload()
    {
        if (ClientDownload is not null) return ClientDownload;
        var jarId = string.IsNullOrWhiteSpace(Jar) ? Id : Jar;
        return new HmclDownloadInfo($"{DefaultVersionDownloadUrl}{jarId}/{jarId}.jar");
    }

    public HmclInstanceManifest MergeParent(HmclInstanceManifest parent) => new(
        Id: Id,
        MinecraftArguments: MinecraftArguments ?? parent.MinecraftArguments,
        Arguments: HmclArguments.Merge(parent.Arguments, Arguments),
        MainClass: MainClass ?? parent.MainClass,
        InheritsFrom: null,
        Jar: Jar ?? parent.Jar,
        AssetIndex: AssetIndex ?? parent.AssetIndex,
        Assets: Assets ?? parent.Assets,
        JavaVersion: JavaVersion ?? parent.JavaVersion,
        Libraries: HmclArguments.ConcatLists(Libraries, parent.Libraries),
        ClientDownload: ClientDownload ?? parent.ClientDownload,
        ReleaseType: ReleaseType ?? parent.ReleaseType,
        Root: true,
        IsHidden: IsHidden,
        Patches: HmclArguments.ConcatLists(
            HmclArguments.ConcatLists(parent.Patches, [ToHiddenPatch()]),
            Patches));

    public HmclInstanceManifest ApplyPatch(HmclInstancePatch patch) => this with
    {
        MinecraftArguments = patch.MinecraftArguments ?? MinecraftArguments,
        Arguments = HmclArguments.Merge(Arguments, patch.Arguments),
        MainClass = patch.MainClass ?? MainClass,
        AssetIndex = patch.AssetIndex ?? AssetIndex,
        Assets = patch.Assets ?? Assets,
        JavaVersion = patch.JavaVersion ?? JavaVersion,
        Libraries = patch.Libraries is null ? Libraries : HmclArguments.ConcatLists(Libraries, patch.Libraries),
        ClientDownload = patch.ClientDownload ?? ClientDownload,
        ReleaseType = patch.ReleaseType ?? ReleaseType
    };

    private HmclInstancePatch ToHiddenPatch() => new(
        $"resolved.{Id}", null, int.MinValue, MinecraftArguments, Arguments, MainClass, InheritsFrom, Jar,
        AssetIndex, Assets, JavaVersion, Libraries, ClientDownload, ReleaseType, true);
}

public sealed record ResolvedLaunchInstance(
    string InstanceId,
    string GameDirectory,
    string InstanceDirectory,
    string ManifestFilePath,
    string PrimaryJarPath,
    HmclInstanceManifest RawManifest,
    HmclInstanceManifest ResolvedManifest,
    HmclInstanceManifest LaunchManifest,
    string? DetectedGameVersion,
    HmclGameComponentAnalyzer Analyzer);

/// <summary>
/// Loads and resolves official/HMCL/TLauncher version JSON manifests including <c>inheritsFrom</c> and <c>patches</c>.
/// Matches <c>DefaultGameRepositorySnapshot.resolve</c>.
/// </summary>
public static class HmclManifestLoader
{
    public static ResolvedLaunchInstance LoadAndResolve(
        string gameDirectory,
        string versionFolderName,
        string? fallbackGameVersion = null)
    {
        var fullGameDir = Path.GetFullPath(gameDirectory);
        var versionsDir = Path.Combine(fullGameDir, "versions");
        var instanceDir = Path.Combine(versionsDir, versionFolderName);
        var manifestPath = FindManifestFile(instanceDir, versionFolderName)
            ?? throw new FileNotFoundException($"找不到实例的版本清单 JSON：{Path.Combine(instanceDir, versionFolderName + ".json")}");

        var rawManifest = ParseManifestFile(manifestPath, versionFolderName);
        var resolved = ResolveInheritanceAndPatches(rawManifest, versionsDir, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var primaryJar = ResolvePrimaryJarPath(versionsDir, versionFolderName, manifestPath, resolved);
        var detectedVersion = HmclGameVersionDetector.Detect(primaryJar)
            ?? rawManifest.EffectivePatches.FirstOrDefault(p => string.Equals(p.Id, "game", StringComparison.OrdinalIgnoreCase))?.Version
            ?? fallbackGameVersion;

        var repaired = HmclManifestNormalizer.RepairForLaunch(resolved);
        var analyzerSource = rawManifest.InheritsFrom is null && rawManifest.EffectivePatches.Any(p => string.Equals(p.Id, "game", StringComparison.OrdinalIgnoreCase))
            ? rawManifest
            : repaired;
        var analyzer = HmclGameComponentAnalyzer.Analyze(analyzerSource, repaired, detectedVersion);

        return new ResolvedLaunchInstance(
            versionFolderName,
            fullGameDir,
            instanceDir,
            manifestPath,
            primaryJar,
            rawManifest,
            resolved,
            repaired,
            detectedVersion,
            analyzer);
    }

    public static HmclInstanceManifest ParseManifestJson(string jsonText, string? fallbackId = null)
    {
        using var doc = JsonDocument.Parse(jsonText, new JsonDocumentOptions { MaxDepth = 64, CommentHandling = JsonCommentHandling.Skip });
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("版本清单根节点必须是 JSON 对象。");
        return ParseManifestElement(doc.RootElement, fallbackId);
    }

    public static HmclInstanceManifest ParseManifestFile(string path, string? fallbackId = null) =>
        ParseManifestJson(File.ReadAllText(path), fallbackId);

    private static string? FindManifestFile(string instanceDir, string versionFolderName)
    {
        if (!Directory.Exists(instanceDir)) return null;
        var conventional = Path.Combine(instanceDir, versionFolderName + ".json");
        if (File.Exists(conventional)) return conventional;
        // Fallback: single version json inside folder matching HMCL non-conventional manifest discovery.
        var candidates = Directory.EnumerateFiles(instanceDir, "*.json", SearchOption.TopDirectoryOnly)
            .Where(f => !Path.GetFileName(f).Equals("hmclversion.cfg", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        foreach (var candidate in candidates)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(candidate));
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && (doc.RootElement.TryGetProperty("mainClass", out _)
                        || doc.RootElement.TryGetProperty("inheritsFrom", out _)
                        || doc.RootElement.TryGetProperty("patches", out _)))
                    return candidate;
            }
            catch (Exception exception) when (exception is IOException or JsonException) { }
        }
        return null;
    }

    private static string ResolvePrimaryJarPath(string versionsDir, string versionFolderName, string manifestPath, HmclInstanceManifest resolved)
    {
        var jarId = !string.IsNullOrWhiteSpace(resolved.Jar) ? resolved.Jar : versionFolderName;
        if (!string.Equals(jarId, versionFolderName, StringComparison.OrdinalIgnoreCase))
        {
            var otherDir = Path.Combine(versionsDir, jarId);
            var otherManifest = FindManifestFile(otherDir, jarId);
            if (otherManifest is not null)
            {
                var otherJar = Path.ChangeExtension(otherManifest, ".jar");
                if (File.Exists(otherJar)) return otherJar;
            }
            var conventionalOther = Path.Combine(otherDir, jarId + ".jar");
            if (File.Exists(conventionalOther)) return conventionalOther;
        }

        var siblingJar = Path.ChangeExtension(manifestPath, ".jar");
        if (File.Exists(siblingJar)) return siblingJar;

        var fallbackFolderJar = Path.Combine(versionsDir, versionFolderName, versionFolderName + ".jar");
        if (File.Exists(fallbackFolderJar)) return fallbackFolderJar;

        return !string.Equals(jarId, versionFolderName, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(versionsDir, jarId, jarId + ".jar")
            : siblingJar;
    }

    private static HmclInstanceManifest ResolveInheritanceAndPatches(
        HmclInstanceManifest manifest,
        string versionsDir,
        HashSet<string> visited)
    {
        HmclInstanceManifest resolved;
        if (string.IsNullOrWhiteSpace(manifest.InheritsFrom))
        {
            if (manifest.IsRoot && manifest.Patches is not null && manifest.Patches.Count > 0)
            {
                resolved = new HmclInstanceManifest(manifest.Id, Root: true, Patches: manifest.Patches);
            }
            else
            {
                resolved = manifest;
            }
            resolved = resolved with { Jar = manifest.Jar ?? manifest.Id };
        }
        else if (!visited.Add(manifest.Id))
        {
            resolved = manifest with { Jar = manifest.Jar ?? manifest.Id, InheritsFrom = null };
        }
        else
        {
            var parentId = manifest.InheritsFrom;
            var parentDir = Path.Combine(versionsDir, parentId);
            var parentPath = FindManifestFile(parentDir, parentId)
                ?? throw new FileNotFoundException($"实例「{manifest.Id}」继承的父版本「{parentId}」不存在，请先安装对应原版版本。");
            var parentRaw = ParseManifestFile(parentPath, parentId);
            var parentResolved = ResolveInheritanceAndPatches(parentRaw, versionsDir, visited);
            resolved = manifest.MergeParent(parentResolved);
        }

        if (manifest.Patches is { Count: > 0 })
        {
            foreach (var patch in manifest.Patches.OrderBy(p => p.EffectivePriority))
                resolved = resolved.ApplyPatch(patch);
        }

        return resolved with { Id = manifest.Id, Patches = null };
    }

    private static HmclInstanceManifest ParseManifestElement(JsonElement root, string? fallbackId)
    {
        var id = Str(root, "id") ?? fallbackId;
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException("版本清单缺少 id 字段。");

        var isTLauncher = root.TryGetProperty("tlauncherVersion", out _);
        return new HmclInstanceManifest(
            Id: id,
            MinecraftArguments: Str(root, "minecraftArguments"),
            Arguments: root.TryGetProperty("arguments", out var argsEl) ? ParseArguments(argsEl) : null,
            MainClass: Str(root, "mainClass"),
            InheritsFrom: Str(root, "inheritsFrom"),
            Jar: Str(root, "jar"),
            AssetIndex: root.TryGetProperty("assetIndex", out var aiEl) ? ParseAssetIndex(aiEl) : null,
            Assets: Str(root, "assets"),
            JavaVersion: root.TryGetProperty("javaVersion", out var jvEl) ? ParseJavaVersion(jvEl) : null,
            Libraries: root.TryGetProperty("libraries", out var libEl) ? ParseLibraries(libEl, isTLauncher) : null,
            ClientDownload: ParseClientDownload(root),
            ReleaseType: Str(root, "type"),
            Root: Bool(root, "root"),
            IsHidden: Bool(root, "hidden") == true,
            Patches: root.TryGetProperty("patches", out var patchesEl) ? ParsePatches(patchesEl) : null);
    }

    private static List<HmclInstancePatch>? ParsePatches(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var list = new List<HmclInstancePatch>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            list.Add(new HmclInstancePatch(
                Id: Str(item, "id"),
                Version: Str(item, "version"),
                Priority: Int(item, "priority"),
                MinecraftArguments: Str(item, "minecraftArguments"),
                Arguments: item.TryGetProperty("arguments", out var a) ? ParseArguments(a) : null,
                MainClass: Str(item, "mainClass"),
                InheritsFrom: Str(item, "inheritsFrom"),
                Jar: Str(item, "jar"),
                AssetIndex: item.TryGetProperty("assetIndex", out var ai) ? ParseAssetIndex(ai) : null,
                Assets: Str(item, "assets"),
                JavaVersion: item.TryGetProperty("javaVersion", out var jv) ? ParseJavaVersion(jv) : null,
                Libraries: item.TryGetProperty("libraries", out var l) ? ParseLibraries(l, false) : null,
                ClientDownload: ParseClientDownload(item),
                ReleaseType: Str(item, "type"),
                IsHidden: Bool(item, "hidden") == true));
        }
        return list;
    }

    private static HmclArguments? ParseArguments(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var game = element.TryGetProperty("game", out var g) ? ParseArgumentList(g) : null;
        var jvm = element.TryGetProperty("jvm", out var j) ? ParseArgumentList(j) : null;
        return new HmclArguments(game, jvm);
    }

    private static List<HmclArgument>? ParseArgumentList(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var list = new List<HmclArgument>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var str = item.GetString();
                if (str is not null) list.Add(new HmclStringArgument(str));
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                var rules = item.TryGetProperty("rules", out var r) ? ParseRules(r) ?? [] : [];
                JsonElement valEl;
                if (item.TryGetProperty("values", out var valuesEl)) valEl = valuesEl;
                else if (item.TryGetProperty("value", out var valueEl)) valEl = valueEl;
                else continue;

                var values = new List<string>();
                if (valEl.ValueKind == JsonValueKind.String)
                {
                    var s = valEl.GetString();
                    if (s is not null) values.Add(s);
                }
                else if (valEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var v in valEl.EnumerateArray())
                        if (v.ValueKind == JsonValueKind.String && v.GetString() is { } s) values.Add(s);
                }
                list.Add(new HmclRuledArgument(rules, values));
            }
        }
        return list;
    }

    private static List<HmclLibrary>? ParseLibraries(JsonElement element, bool isTLauncher)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var list = new List<HmclLibrary>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var name = Str(item, "name");
            if (!HmclArtifact.TryParse(name, out var artifact)) continue;

            HmclLibrariesDownloadInfo? downloads = null;
            if (isTLauncher && !item.TryGetProperty("downloads", out _))
            {
                var art = item.TryGetProperty("artifact", out var aEl) ? ParseDownloadInfo(aEl) : null;
                var cls = item.TryGetProperty("classifies", out var cEl) ? ParseClassifiers(cEl)
                    : item.TryGetProperty("classifiers", out var cEl2) ? ParseClassifiers(cEl2) : null;
                if (art is not null || cls is not null) downloads = new HmclLibrariesDownloadInfo(art, cls);
            }
            else if (item.TryGetProperty("downloads", out var dlEl) && dlEl.ValueKind == JsonValueKind.Object)
            {
                var art = dlEl.TryGetProperty("artifact", out var aEl) ? ParseDownloadInfo(aEl) : null;
                var cls = dlEl.TryGetProperty("classifiers", out var cEl) ? ParseClassifiers(cEl)
                    : dlEl.TryGetProperty("classifies", out var cEl2) ? ParseClassifiers(cEl2) : null;
                downloads = new HmclLibrariesDownloadInfo(art, cls);
            }

            List<string>? checksums = null;
            if (item.TryGetProperty("checksums", out var csEl) && csEl.ValueKind == JsonValueKind.Array)
            {
                checksums = [];
                foreach (var c in csEl.EnumerateArray())
                    if (c.ValueKind == JsonValueKind.String && c.GetString() is { } s) checksums.Add(s);
            }

            HmclExtractRules? extract = null;
            if (item.TryGetProperty("extract", out var exEl) && exEl.ValueKind == JsonValueKind.Object
                && exEl.TryGetProperty("exclude", out var exclEl) && exclEl.ValueKind == JsonValueKind.Array)
            {
                var excludes = new List<string>();
                foreach (var e in exclEl.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.String && e.GetString() is { } s) excludes.Add(s);
                extract = new HmclExtractRules(excludes);
            }

            Dictionary<string, string>? natives = null;
            if (item.TryGetProperty("natives", out var natEl) && natEl.ValueKind == JsonValueKind.Object)
            {
                natives = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var prop in natEl.EnumerateObject())
                    if (prop.Value.ValueKind == JsonValueKind.String && prop.Value.GetString() is { } s)
                        natives[prop.Name] = s;
            }

            var rules = item.TryGetProperty("rules", out var rulesEl) ? ParseRules(rulesEl) : null;
            var hint = Str(item, "hint") ?? Str(item, "MMC-hint");
            var fileNameOverride = Str(item, "filename") ?? Str(item, "MMC-filename");

            list.Add(new HmclLibrary(
                artifact,
                Str(item, "url"),
                downloads,
                checksums,
                extract,
                natives,
                rules,
                hint,
                fileNameOverride,
                item.GetRawText().Length));
        }
        return list;
    }

    private static Dictionary<string, HmclDownloadInfo>? ParseClassifiers(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var map = new Dictionary<string, HmclDownloadInfo>(StringComparer.Ordinal);
        foreach (var prop in element.EnumerateObject())
        {
            var info = ParseDownloadInfo(prop.Value);
            if (info is not null) map[prop.Name] = info;
        }
        return map;
    }

    private static List<HmclCompatibilityRule>? ParseRules(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var list = new List<HmclCompatibilityRule>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var action = string.Equals(Str(item, "action"), "disallow", StringComparison.OrdinalIgnoreCase)
                ? HmclRuleAction.Disallow
                : HmclRuleAction.Allow;
            HmclOsRestriction? os = null;
            if (item.TryGetProperty("os", out var osEl) && osEl.ValueKind == JsonValueKind.Object)
                os = new HmclOsRestriction(Str(osEl, "name"), Str(osEl, "version"), Str(osEl, "arch"));
            Dictionary<string, bool>? features = null;
            if (item.TryGetProperty("features", out var fEl) && fEl.ValueKind == JsonValueKind.Object)
            {
                features = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var prop in fEl.EnumerateObject())
                    if (prop.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        features[prop.Name] = prop.Value.GetBoolean();
            }
            list.Add(new HmclCompatibilityRule(action, os, features));
        }
        return list;
    }

    private static HmclDownloadInfo? ParseClientDownload(JsonElement root) =>
        root.TryGetProperty("downloads", out var dl) && dl.ValueKind == JsonValueKind.Object
            && dl.TryGetProperty("client", out var client)
            ? ParseDownloadInfo(client)
            : null;

    private static HmclDownloadInfo? ParseDownloadInfo(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        return new HmclDownloadInfo(
            Url: Str(element, "url"),
            Sha1: Str(element, "sha1"),
            Size: Long(element, "size"),
            Path: Str(element, "path"),
            Id: Str(element, "id"));
    }

    private static HmclAssetIndexInfo? ParseAssetIndex(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var id = Str(element, "id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        return new HmclAssetIndexInfo(id, Str(element, "url"), Str(element, "sha1"), Long(element, "size"), Long(element, "totalSize"));
    }

    private static HmclGameJavaVersion? ParseJavaVersion(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var major = Int(element, "majorVersion");
        return major.HasValue ? new HmclGameJavaVersion(Str(element, "component"), major.Value) : null;
    }

    private static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var r) ? r : null;

    private static long? Long(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var r) ? r : null;

    private static bool? Bool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
