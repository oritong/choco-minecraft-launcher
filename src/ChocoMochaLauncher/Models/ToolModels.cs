using System.IO;

namespace ChocoMochaLauncher.Models;

public sealed class ToolSettings
{
    public string? VsCodePath { get; set; }
}

public enum VsCodeDetectionSource
{
    None = 0,
    Manual = 1,
    RegistryAppPaths = 2,
    RegistryUninstall = 3,
    RegistryProtocol = 4,
    DefaultDirectory = 5,
    PathEnvironment = 6,
    WhereCommand = 7,
    WindowsApps = 8,
    FixedDriveScan = 9
}

public sealed record VsCodeInstallation(
    string ExecutablePath,
    VsCodeDetectionSource Source,
    string? Version = null,
    bool IsInsiders = false,
    bool IsCommandScript = false)
{
    public string DisplayName => IsInsiders ? "VS Code Insiders" : "Visual Studio Code";
    public string DisplayFolder => Path.GetDirectoryName(ExecutablePath) ?? ExecutablePath;
    public bool IsStillAvailable => File.Exists(ExecutablePath);

    public string SourceDisplayName => Source switch
    {
        VsCodeDetectionSource.Manual => "手动指定",
        VsCodeDetectionSource.RegistryAppPaths => "注册表（App Paths）",
        VsCodeDetectionSource.RegistryUninstall => "注册表（安装信息）",
        VsCodeDetectionSource.RegistryProtocol => "注册表（协议关联）",
        VsCodeDetectionSource.DefaultDirectory => "默认安装目录",
        VsCodeDetectionSource.PathEnvironment => "PATH 环境变量",
        VsCodeDetectionSource.WhereCommand => "where 命令",
        VsCodeDetectionSource.WindowsApps => "WindowsApps",
        VsCodeDetectionSource.FixedDriveScan => "磁盘扫描",
        _ => "未检测到"
    };

    public string SummaryLine => string.IsNullOrWhiteSpace(Version)
        ? $"{DisplayName} · {SourceDisplayName}"
        : $"{DisplayName} {Version} · {SourceDisplayName}";
}

public sealed record VsCodeDetectionState(
    VsCodeInstallation? Active,
    IReadOnlyList<VsCodeInstallation> Candidates,
    string? ManualPath,
    string? InvalidManualReason,
    DateTimeOffset? LastCheckedUtc)
{
    public static VsCodeDetectionState Empty { get; } = new(null, [], null, null, null);
    public bool IsAvailable => Active is not null && Active.IsStillAvailable;
    public bool HasManualOverride => !string.IsNullOrWhiteSpace(ManualPath);
}

public sealed record VsCodeDetectResult(
    VsCodeDetectionState State,
    bool ClearedInvalidManualPath);
