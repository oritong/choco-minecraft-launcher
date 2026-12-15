namespace ChocoMochaLauncher.Models;

public sealed record SettingOption<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public static class SettingOptions
{
    public static IReadOnlyList<SettingOption<InheritChoice>> Inherit { get; } =
    [
        new("跟随全局", InheritChoice.Inherit),
        new("开启", InheritChoice.On),
        new("关闭", InheritChoice.Off)
    ];

    public static IReadOnlyList<SettingOption<JavaMode>> Java { get; } =
    [
        new("自动选择", JavaMode.Auto),
        new("自动选择指定版本", JavaMode.VersionRange),
        new("使用实例文件夹中的 Java", JavaMode.InstanceBundled),
        new("使用指定的 Java", JavaMode.CustomPath)
    ];

    public static IReadOnlyList<SettingOption<MemoryMode>> Memory { get; } =
    [
        new("跟随全局", MemoryMode.Inherit),
        new("自动配置", MemoryMode.Auto),
        new("自定义", MemoryMode.Custom)
    ];

    public static IReadOnlyList<SettingOption<GcMode>> Gc { get; } =
    [
        new("跟随全局", GcMode.Inherit),
        new("自动", GcMode.Auto),
        new("G1GC", GcMode.G1),
        new("ZGC", GcMode.Zgc),
        new("自定义", GcMode.Custom)
    ];
}
