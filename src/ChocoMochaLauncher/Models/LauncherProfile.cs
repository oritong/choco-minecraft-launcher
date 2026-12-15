namespace ChocoMochaLauncher.Models;

/// <summary>A locally stored launcher profile. It does not imply that game files are installed.</summary>
public sealed record LauncherProfile(Guid Id, string Name, DateTimeOffset CreatedAt);
