namespace ChocoMochaLauncher.Models;

public enum InstanceResourceKind
{
    Mods,
    ResourcePacks,
    ShaderPacks,
    Saves
}

public sealed record InstanceResourceItem(
    string Id,
    InstanceResourceKind Kind,
    string FileName,
    string DisplayName,
    string? ModId,
    string? Version,
    string? LoaderHint,
    string? Description,
    bool IsEnabled,
    bool CanToggleEnable,
    long SizeBytes,
    DateTimeOffset LastModified,
    string FullPath,
    bool IsDirectory,
    bool IsDuplicateModId = false);

public sealed record InstanceResourceScanResult(
    InstanceResourceKind Kind,
    string? FolderPath,
    IReadOnlyList<InstanceResourceItem> Items,
    IReadOnlyList<string> DuplicateModIds,
    string? Error = null);
