using System.IO;
using System.Text.Json.Serialization;

namespace ChocoMochaLauncher.Models;

public sealed class InstanceLibrary
{
    public int SchemaVersion { get; set; } = 3;
    public string? CurrentInstanceKey { get; set; }
    public List<GameFolder> Folders { get; set; } = [];
    public Dictionary<string, InstanceOverride> Instances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LegacyProfile> LegacyProfiles { get; set; } = [];
}

public sealed class GameFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore]
    public bool IsAvailable => Directory.Exists(Path);

    [JsonIgnore]
    public string DisplayLabel
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DisplayName)) return DisplayName;
            var trimmed = Path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            return trimmed.Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
                .LastOrDefault(part => !string.IsNullOrWhiteSpace(part)) ?? Path;
        }
    }

    public override string ToString() => DisplayLabel;
}

public sealed class InstanceOverride
{
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
    public bool IsFavorite { get; set; }
    public InstanceIcon Icon { get; set; } = new();
    public DateTimeOffset? LastLaunchedAt { get; set; }
    public InstanceSettings Settings { get; set; } = new();
}

public enum InstanceVersionKind
{
    Release,
    Snapshot,
    Old,
    AprilFools,
    Unknown
}

public sealed class InstanceIcon
{
    public string Kind { get; set; } = "auto";
    public string? Value { get; set; }

    public override string ToString() => Value ?? Kind;
}

public sealed class LegacyProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public enum InheritChoice { Inherit, On, Off }
public enum JavaMode { Auto, VersionRange, InstanceBundled, CustomPath }
public enum MemoryMode { Inherit, Auto, Custom }
public enum GcMode { Inherit, Auto, G1, Zgc, Custom }

public enum InstanceFolderKind
{
    InstanceRoot,
    Saves,
    Mods,
    ResourcePacks,
    ShaderPacks,
    Config,
    Logs,
    Schematics,
    Screenshots
}

public sealed class InstanceSettings
{
    public InheritChoice VersionIsolation { get; set; } = InheritChoice.Inherit;
    public string? WindowTitle { get; set; }
    public string? CustomInfo { get; set; }
    public JavaMode JavaMode { get; set; } = JavaMode.Auto;
    public string? JavaVersionRange { get; set; }
    public string? JavaPath { get; set; }
    public JavaPreference? JavaPreference { get; set; }
    public MemoryMode MemoryMode { get; set; } = MemoryMode.Inherit;
    public int? MemoryMb { get; set; }
    public InheritChoice MemoryOptimization { get; set; } = InheritChoice.Inherit;
    public string? AccountId { get; set; }
    public string? AutoJoinServer { get; set; }
    public string? JvmArgs { get; set; }
    public string? GameArgs { get; set; }
    public GcMode GcMode { get; set; } = GcMode.Inherit;
    public string? PreLaunchCommand { get; set; }
    public bool WaitForPreLaunch { get; set; }
    public bool DisableModUpdate { get; set; }
    public bool SkipFileCheck { get; set; }
    public bool DisableJavaLaunchWrapper { get; set; }
    public bool DisableLwjglUnsafeAgent { get; set; }
    public int? ResolutionWidth { get; set; }
    public int? ResolutionHeight { get; set; }
    public bool Fullscreen { get; set; }
}

public sealed record MinecraftInstance(
    Guid FolderId,
    string FolderName,
    string VersionFolderName,
    string Path,
    string DisplayName,
    string? MinecraftVersion,
    string Loader,
    string? LoaderVersion,
    bool IsBroken,
    string? Error,
    DateTimeOffset DiscoveredAt,
    string? InstallKind = null,
    string? InstallStatus = null,
    string? OptiFineVersion = null,
    InstanceVersionKind VersionKind = InstanceVersionKind.Release)
{
    public string Key => $"{FolderId:N}/{VersionFolderName.ToLowerInvariant()}";

    public string LoaderDisplay
    {
        get
        {
            if (IsBroken) return "未知";
            var value = string.IsNullOrWhiteSpace(LoaderVersion) ? Loader : $"{Loader} {LoaderVersion}";
            return string.IsNullOrWhiteSpace(OptiFineVersion) ? value : $"{value} + OptiFine";
        }
    }
}
