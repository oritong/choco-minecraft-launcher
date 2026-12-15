namespace ChocoMochaLauncher.Models;

public enum AfterLaunchBehavior
{
    OpenLaunchLog,
    MinimizeLauncher,
    KeepWindow
}

public sealed class LauncherRuntimeSettings
{
    public int SchemaVersion { get; set; } = 1;
    public InheritChoice DefaultVersionIsolation { get; set; } = InheritChoice.On;
    public MemoryMode DefaultMemoryMode { get; set; } = MemoryMode.Auto;
    public int DefaultMemoryMb { get; set; } = 4096;
    public AfterLaunchBehavior AfterLaunch { get; set; } = AfterLaunchBehavior.OpenLaunchLog;
    public int MaxConcurrentDownloads { get; set; } = 4;
    public bool ConfirmExitWithActiveWork { get; set; } = true;

    public static LauncherRuntimeSettings Defaults() => new();

    public LauncherRuntimeSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        DefaultVersionIsolation = DefaultVersionIsolation,
        DefaultMemoryMode = DefaultMemoryMode,
        DefaultMemoryMb = DefaultMemoryMb,
        AfterLaunch = AfterLaunch,
        MaxConcurrentDownloads = MaxConcurrentDownloads,
        ConfirmExitWithActiveWork = ConfirmExitWithActiveWork
    };

    public void Normalize()
    {
        SchemaVersion = 1;
        if (DefaultVersionIsolation is not (InheritChoice.On or InheritChoice.Off))
            DefaultVersionIsolation = InheritChoice.On;
        if (DefaultMemoryMode is not (MemoryMode.Auto or MemoryMode.Custom))
            DefaultMemoryMode = MemoryMode.Auto;
        DefaultMemoryMb = Math.Clamp(DefaultMemoryMb, 1024, 32768);
        if (!Enum.IsDefined(AfterLaunch))
            AfterLaunch = AfterLaunchBehavior.OpenLaunchLog;
        MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, 1, 8);
    }
}
