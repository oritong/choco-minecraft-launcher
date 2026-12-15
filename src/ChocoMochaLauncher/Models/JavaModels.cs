using System.IO;

namespace ChocoMochaLauncher.Models;

public enum JavaBrand
{
    EclipseTemurin,
    Liberica,
    Zulu,
    Corretto,
    Microsoft,
    IBMSemeru,
    Oracle,
    Dragonwell,
    TencentKona,
    OpenJDK,
    GraalVmCommunity,
    JetBrains,
    Unknown
}

public enum JavaSource
{
    AutoScanned,
    AutoInstalled,
    ManualAdded
}

public enum MachineArchitecture
{
    X86,
    X64,
    Arm64,
    Unknown
}

public enum SettingsSection
{
    General,
    Appearance,
    Java,
    Download,
    Launcher,
    About
}

public sealed record JavaInstallation(
    string JavaFolder,
    Version Version,
    JavaBrand Brand,
    MachineArchitecture Architecture,
    bool Is64Bit,
    bool IsJre)
{
    public string JavaExePath => Path.Combine(JavaFolder, "java.exe");
    public string? JavawExePath => File.Exists(Path.Combine(JavaFolder, "javaw.exe")) ? Path.Combine(JavaFolder, "javaw.exe") : null;
    public int MajorVersion => Version.Major == 1 ? Version.Minor : Version.Major;
    public bool IsStillAvailable => File.Exists(JavaExePath);
    public string DisplayName => $"{(IsJre ? "JRE" : "JDK")} {MajorVersion}";
    public string DisplayDetail => $"{DisplayName} · {Brand} · {(Is64Bit ? "64 Bit" : "32 Bit")} · {JavaFolder}";

    public static Version NormalizeVersion(Version version) => version.Major == 1
        ? new Version(Math.Max(0, version.Minor), Math.Max(0, version.Build), Math.Max(0, version.Revision))
        : version;
}

public sealed class JavaEntry
{
    public required JavaInstallation Installation { get; init; }
    public bool IsEnabled { get; set; } = true;
    public JavaSource Source { get; set; } = JavaSource.AutoScanned;
    public override string ToString() => $"[{(IsEnabled ? "✓" : " ")}] {Installation.DisplayDetail}";
}

public sealed class JavaSettings
{
    public string? SelectedPath { get; set; }
    public List<JavaEntrySettings> Entries { get; set; } = [];
    public int ListVersion { get; set; }
}

public sealed class JavaEntrySettings
{
    public string Path { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public JavaSource Source { get; set; } = JavaSource.AutoScanned;
}

public sealed record JavaScanResult(int Found, int Added, IReadOnlyList<JavaEntry> Entries);
public sealed record JavaSelectionResult(JavaEntry Entry, string? Warning = null);
