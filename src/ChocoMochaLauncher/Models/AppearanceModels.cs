namespace ChocoMochaLauncher.Models;

public enum LauncherThemeMode
{
    Light,
    Dark,
    System
}

public enum SurfaceMaterial
{
    Acrylic,
    Mica,
    Solid
}

public sealed class AppearanceSettings
{
    public const double MinGlassOpacity = 0.55;
    public const double MaxGlassOpacity = 0.94;
    public const double DefaultGlassOpacity = 0.78;

    public const double MinBackgroundBlur = 0;
    public const double MaxBackgroundBlur = 48;
    public const double DefaultBackgroundBlur = 24;

    public const double MinBackgroundImageOpacity = 0.10;
    public const double MaxBackgroundImageOpacity = 0.85;
    public const double DefaultBackgroundImageOpacity = 0.42;

    public LauncherThemeMode Theme { get; set; } = LauncherThemeMode.Light;
    public SurfaceMaterial Material { get; set; } = SurfaceMaterial.Acrylic;
    public bool ShowAmbientGlow { get; set; } = true;
    public double GlassOpacity { get; set; } = DefaultGlassOpacity;
    public string? BackgroundImagePath { get; set; }
    public double BackgroundBlurRadius { get; set; } = DefaultBackgroundBlur;
    public double BackgroundImageOpacity { get; set; } = DefaultBackgroundImageOpacity;

    public static AppearanceSettings Defaults() => new();

    public AppearanceSettings Clone() => new()
    {
        Theme = Theme,
        Material = Material,
        ShowAmbientGlow = ShowAmbientGlow,
        GlassOpacity = GlassOpacity,
        BackgroundImagePath = BackgroundImagePath,
        BackgroundBlurRadius = BackgroundBlurRadius,
        BackgroundImageOpacity = BackgroundImageOpacity
    };

    public void Normalize()
    {
        if (!Enum.IsDefined(Theme)) Theme = LauncherThemeMode.Light;
        if (!Enum.IsDefined(Material)) Material = SurfaceMaterial.Acrylic;
        GlassOpacity = double.IsFinite(GlassOpacity)
            ? Math.Clamp(Math.Round(GlassOpacity, 2), MinGlassOpacity, MaxGlassOpacity)
            : DefaultGlassOpacity;
        BackgroundBlurRadius = double.IsFinite(BackgroundBlurRadius)
            ? Math.Clamp(Math.Round(BackgroundBlurRadius, 1), MinBackgroundBlur, MaxBackgroundBlur)
            : DefaultBackgroundBlur;
        BackgroundImageOpacity = double.IsFinite(BackgroundImageOpacity)
            ? Math.Clamp(Math.Round(BackgroundImageOpacity, 2), MinBackgroundImageOpacity, MaxBackgroundImageOpacity)
            : DefaultBackgroundImageOpacity;
        BackgroundImagePath = string.IsNullOrWhiteSpace(BackgroundImagePath)
            ? null
            : BackgroundImagePath.Trim();
    }
}
