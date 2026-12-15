using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed record AppliedThemeState(
    bool IsDark,
    SurfaceMaterial Material,
    bool IsGlass,
    Color SolidWindowColor,
    double NoiseOpacity,
    bool ShowAmbientGlow,
    double GlassOpacity);

public static class ThemeManager
{
    public static AppliedThemeState Current { get; private set; } = new(
        IsDark: false,
        Material: SurfaceMaterial.Acrylic,
        IsGlass: true,
        SolidWindowColor: Color.FromRgb(0xFB, 0xF2, 0xE3),
        NoiseOpacity: 0.024,
        ShowAmbientGlow: true,
        GlassOpacity: AppearanceSettings.DefaultGlassOpacity);

    public static AppliedThemeState Apply(
        ResourceDictionary resources,
        AppearanceSettings settings,
        bool hasActiveWallpaper = false)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = settings.Clone();
        normalized.Normalize();

        var isDark = WindowBackdropService.ResolveIsDarkTheme(normalized.Theme);
        var isGlass = normalized.Material != SurfaceMaterial.Solid;
        var g = normalized.GlassOpacity;

        if (isDark)
        {
            ApplyDarkPalette(resources, normalized.Material, isGlass, g, hasActiveWallpaper);
        }
        else
        {
            ApplyLightPalette(resources, normalized.Material, isGlass, g, hasActiveWallpaper);
        }

        var solidColor = isDark
            ? Color.FromRgb(0x18, 0x10, 0x0C)
            : Color.FromRgb(0xFB, 0xF2, 0xE3);

        var noiseOpacity = !isGlass ? 0d : isDark ? 0.032 : 0.024;

        Current = new AppliedThemeState(
            IsDark: isDark,
            Material: normalized.Material,
            IsGlass: isGlass,
            SolidWindowColor: solidColor,
            NoiseOpacity: noiseOpacity,
            ShowAmbientGlow: isGlass && normalized.ShowAmbientGlow,
            GlassOpacity: g);

        return Current;
    }

    private static void ApplyLightPalette(
        ResourceDictionary r,
        SurfaceMaterial material,
        bool isGlass,
        double g,
        bool hasWallpaper)
    {
        var wallpaperFactor = hasWallpaper ? -0.10 : 0d;
        var canvasAlpha = material switch
        {
            SurfaceMaterial.Solid => 1.0,
            SurfaceMaterial.Mica => Math.Clamp(g * 0.60 + wallpaperFactor, 0.28, 0.68),
            _ => Math.Clamp(g * 0.70 + wallpaperFactor, 0.34, 0.76)
        };
        var sidebarAlphaTop = material switch
        {
            SurfaceMaterial.Solid => 1.0,
            SurfaceMaterial.Mica => Math.Clamp(0.64 + g * 0.22 + wallpaperFactor * 0.5, 0.72, 0.90),
            _ => Math.Clamp(0.70 + g * 0.19 + wallpaperFactor * 0.5, 0.76, 0.92)
        };
        var sidebarAlphaBottom = material == SurfaceMaterial.Solid
            ? 1.0
            : Math.Clamp(sidebarAlphaTop + 0.04, 0.76, 0.95);

        var cardAlpha = isGlass ? g : 1.0;
        var softSurfaceAlpha = isGlass ? Math.Clamp(g * 0.74, 0.42, 0.82) : 1.0;
        var insetAlpha = isGlass ? Math.Clamp(g * 0.70, 0.38, 0.78) : 1.0;
        var borderAlpha = isGlass ? Math.Clamp(g * 0.84, 0.48, 0.88) : 1.0;
        var strongBorderAlpha = isGlass ? Math.Clamp(g * 0.92, 0.56, 0.94) : 1.0;

        // Window & canvas layers
        SetBrush(r, "BrushWindowSolid", Rgb(0xFB, 0xF2, 0xE3));
        SetBrush(r, "BrushCanvasOverlay", isGlass
            ? Rgba(0xFF, 0xF7, 0xEC, canvasAlpha)
            : Rgb(0xFB, 0xF2, 0xE3));

        SetVerticalGradient(r, "SidebarGradient",
            Rgba(0x27, 0x17, 0x10, sidebarAlphaTop),
            Rgba(0x1B, 0x0F, 0x0A, sidebarAlphaBottom));

        r["BrushSidebarDivider"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xF6, 0xEB, 0.34)),
                (0.5, Rgba(0xE8, 0xD0, 0xB3, 0.20)),
                (1.0, Rgba(0xFF, 0xF6, 0xEB, 0.28)))
            : MakeSolid(Rgb(0x42, 0x2C, 0x21));

        r["BrushSidebarTopSheen"] = isGlass
            ? MakeDiagonalGradient(
                (0.0, Rgba(0xFF, 0xF4, 0xE6, 0.12)),
                (0.42, Rgba(0xFF, 0xF4, 0xE6, 0.02)),
                (1.0, Rgba(0xFF, 0xF4, 0xE6, 0.0)))
            : MakeSolid(Colors.Transparent);

        // Cream surfaces (cards, canvas, insets, borders)
        SetBrush(r, "BrushCream50", isGlass ? Rgba(0xFF, 0xFC, 0xF7, cardAlpha) : Rgb(0xFF, 0xFA, 0xF1));
        SetBrush(r, "BrushCream100", isGlass ? Rgba(0xFF, 0xF6, 0xE9, softSurfaceAlpha) : Rgb(0xFB, 0xF2, 0xE3));
        SetBrush(r, "BrushCream200", isGlass ? Rgba(0xF0, 0xE0, 0xC9, insetAlpha) : Rgb(0xF3, 0xE6, 0xD2));
        SetBrush(r, "BrushCream300", isGlass ? Rgba(0xDC, 0xC4, 0xA3, borderAlpha) : Rgb(0xE9, 0xD8, 0xBE));
        SetBrush(r, "BrushCream400", isGlass ? Rgba(0xCF, 0xAF, 0x88, strongBorderAlpha) : Rgb(0xDC, 0xC5, 0xA4));

        // Glass specular rim borders & floating popup surfaces
        r["BrushCardBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xFF, 0xFF, 0.92)),
                (0.28, Rgba(0xE8, 0xD3, 0xB6, 0.64)),
                (1.0, Rgba(0xCE, 0xB2, 0x8D, 0.50)))
            : MakeSolid(Rgb(0xE9, 0xD8, 0xBE));

        r["BrushHeroBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xFF, 0xFF, 0.95)),
                (0.32, Rgba(0xF5, 0xC7, 0x93, 0.72)),
                (1.0, Rgba(0xE0, 0xB6, 0x88, 0.52)))
            : MakeSolid(Rgb(0xEE, 0xD3, 0xB4));

        r["BrushInputBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xFF, 0xFF, 0.82)),
                (0.35, Rgba(0xDF, 0xC7, 0xA6, 0.72)),
                (1.0, Rgba(0xCE, 0xB1, 0x8B, 0.76)))
            : MakeSolid(Rgb(0xE9, 0xD8, 0xBE));

        SetBrush(r, "BrushPopupSurface", isGlass ? Rgba(0xFF, 0xFB, 0xF4, 0.94) : Rgb(0xFF, 0xFA, 0xF1));
        SetBrush(r, "BrushHeaderBar", isGlass ? Rgba(0xFF, 0xFA, 0xF2, 0.24) : Colors.Transparent);
        SetBrush(r, "BrushHeaderDivider", isGlass ? Rgba(0xD9, 0xC0, 0x9E, 0.34) : Rgba(0xE9, 0xD8, 0xBE, 0.55));

        // Cocoa ink tokens
        SetBrush(r, "BrushCocoa900", Rgb(0x20, 0x13, 0x0C));
        SetBrush(r, "BrushCocoa800", Rgb(0x2E, 0x1D, 0x15));
        SetBrush(r, "BrushCocoa700", Rgb(0x3F, 0x28, 0x1C));
        SetBrush(r, "BrushCocoa600", Rgb(0x55, 0x38, 0x26));
        SetBrush(r, "BrushCocoa500", Rgb(0x6F, 0x4C, 0x36));
        SetBrush(r, "BrushCocoa400", Rgb(0x8F, 0x6A, 0x4A));
        SetBrush(r, "BrushCocoa300", Rgb(0xAE, 0x88, 0x68));
        SetBrush(r, "BrushCocoa100", Rgb(0xEB, 0xD9, 0xC2));

        // Accent orange tokens
        SetBrush(r, "BrushOrange100", isGlass ? Rgba(0xFD, 0xE6, 0xCD, Math.Clamp(g * 0.84, 0.48, 0.86)) : Rgb(0xFD, 0xEB, 0xD7));
        SetBrush(r, "BrushOrange200", isGlass ? Rgba(0xFD, 0xD3, 0xA8, Math.Clamp(g * 0.90, 0.56, 0.92)) : Rgb(0xFD, 0xD9, 0xB4));
        SetBrush(r, "BrushOrange300", Rgb(0xFB, 0xBE, 0x7E));
        SetBrush(r, "BrushOrange400", Rgb(0xF7, 0xA2, 0x4D));
        SetBrush(r, "BrushOrange500", Rgb(0xF0, 0x8A, 0x24));
        SetBrush(r, "BrushOrange600", Rgb(0xD9, 0x6B, 0x0F));
        SetBrush(r, "BrushOrange700", Rgb(0x9E, 0x46, 0x06));

        r["BrushProgressIndeterminate"] = MakeHorizontalGradient(
            (0.0, Rgb(0xFB, 0xBE, 0x7E)),
            (1.0, Rgb(0xF0, 0x8A, 0x24)));

        var heroAlpha = isGlass ? Math.Clamp(g + 0.04, 0.62, 0.94) : 1.0;
        r["HeroGradient"] = MakeDiagonalGradient(
            (0.0, Rgba(0xFC, 0xDF, 0xC2, heroAlpha)),
            (0.55, Rgba(0xFF, 0xF8, 0xEE, heroAlpha)),
            (1.0, Rgba(0xFD, 0xE4, 0xC9, heroAlpha)));

        SetVerticalGradient(r, "PrimaryGradient", Rgb(0xF9, 0xAB, 0x59), Rgb(0xEC, 0x80, 0x19));
        r["BrushPrimaryBorder"] = MakeVerticalGradient(
            (0.0, Rgba(0xFF, 0xED, 0xD6, 0.62)),
            (1.0, Rgba(0xB8, 0x59, 0x06, 0.24)));

        // Semantic brushes
        SetBrush(r, "BrushSuccess", Rgb(0x38, 0x69, 0x33));
        SetBrush(r, "BrushSuccessSoft", isGlass ? Rgba(0xDC, 0xF0, 0xD6, 0.78) : Rgb(0xE3, 0xF0, 0xDF));
        SetBrush(r, "BrushWarning", Rgb(0x82, 0x55, 0x0A));
        SetBrush(r, "BrushWarningSoft", isGlass ? Rgba(0xFF, 0xEC, 0xBE, 0.82) : Rgb(0xFF, 0xF0, 0xC8));
        SetBrush(r, "BrushDanger", Rgb(0xA8, 0x3A, 0x28));
        SetBrush(r, "BrushDangerFill", Rgb(0xB8, 0x3F, 0x2D));
        SetBrush(r, "BrushDangerSoft", isGlass ? Rgba(0xF8, 0xDF, 0xD8, 0.80) : Rgb(0xF8, 0xE4, 0xDE));
        SetBrush(r, "BrushDangerSoftHover", isGlass ? Rgba(0xF2, 0xCC, 0xC3, 0.88) : Rgb(0xF2, 0xD1, 0xC9));
        SetBrush(r, "BrushDangerSoftPressed", isGlass ? Rgba(0xEB, 0xBD, 0xB2, 0.92) : Rgb(0xEB, 0xC3, 0xB9));
        SetBrush(r, "BrushDangerBorder", isGlass ? Rgba(0xE3, 0xB2, 0xA5, 0.82) : Rgb(0xE5, 0xB7, 0xAB));
        SetBrush(r, "BrushInfo", Rgb(0x2D, 0x55, 0x6E));
        SetBrush(r, "BrushInfoSoft", isGlass ? Rgba(0xD8, 0xEC, 0xF7, 0.78) : Rgb(0xDF, 0xEE, 0xF6));

        // Typography & sidebar chrome
        SetBrush(r, "BrushTextPrimary", Rgb(0x24, 0x15, 0x0E));
        SetBrush(r, "BrushTextSecondary", Rgb(0x5B, 0x3C, 0x27));
        SetBrush(r, "BrushTextTertiary", Rgb(0x70, 0x50, 0x38));
        SetBrush(r, "BrushTextOnDark", Rgb(0xFF, 0xF7, 0xEC));
        SetBrush(r, "BrushTextOnDarkSecondary", Rgba(0xFF, 0xF6, 0xE8, 0.78));
        SetBrush(r, "BrushSidebarText", Rgba(0xFF, 0xF6, 0xE8, 0.84));
        SetBrush(r, "BrushSidebarBrandSecondary", Rgba(0xFF, 0xF6, 0xE8, 0.60));
        SetBrush(r, "BrushSidebarHover", Rgba(0xFF, 0xF6, 0xE8, 0.12));
        SetBrush(r, "BrushSidebarSubtle", Rgba(0xFF, 0xF6, 0xE8, 0.08));
        SetBrush(r, "BrushSidebarCardBorder", Rgba(0xFF, 0xF6, 0xE8, 0.16));
        SetBrush(r, "BrushSidebarAvatarBg", Rgb(0x45, 0x2E, 0x21));

        // Caption strip (lives over right canvas)
        SetBrush(r, "BrushCaptionForeground", Rgb(0x4A, 0x30, 0x20));
        SetBrush(r, "BrushCaptionForegroundHover", Rgb(0x20, 0x13, 0x0C));
        SetBrush(r, "BrushCaptionHover", Rgba(0x33, 0x21, 0x1A, 0.09));
        SetBrush(r, "BrushCaptionIconMuted", Rgb(0x7D, 0x5B, 0x42));
        SetBrush(r, "BrushCaptionIconActive", Rgb(0xD9, 0x6B, 0x0F));

        // Control interaction tokens
        SetBrush(r, "BrushSurfaceHover", isGlass ? Rgba(0xFF, 0xFD, 0xF9, Math.Clamp(g + 0.14, 0.74, 0.96)) : Rgb(0xFD, 0xF4, 0xE8));
        SetBrush(r, "BrushSurfacePressed", isGlass ? Rgba(0xEF, 0xDF, 0xC8, 0.80) : Rgb(0xF3, 0xE6, 0xD2));
        SetBrush(r, "BrushBorderHover", Rgb(0xF7, 0xAA, 0x5A));
        SetBrush(r, "BrushBorderFocus", Rgb(0xF0, 0x8A, 0x24));
        SetBrush(r, "BrushMenuHover", isGlass ? Rgba(0xFD, 0xE6, 0xCE, 0.78) : Rgb(0xFD, 0xEB, 0xD7));
        SetBrush(r, "BrushMenuSelected", isGlass ? Rgba(0xFD, 0xD4, 0xAA, 0.86) : Rgb(0xFD, 0xD9, 0xB4));
        SetBrush(r, "BrushMenuDisabledText", Rgb(0x8F, 0x6A, 0x4A));
        SetBrush(r, "BrushMenuDisabledIcon", Rgb(0xB3, 0x8D, 0x6D));
        SetBrush(r, "BrushMenuBadgeSurface", isGlass ? Rgba(0xF0, 0xE0, 0xC9, 0.70) : Rgb(0xF3, 0xE6, 0xD2));
        SetBrush(r, "BrushMenuBorder", isGlass ? Rgba(0xDC, 0xC4, 0xA3, 0.72) : Rgb(0xE9, 0xD8, 0xBE));
        SetBrush(r, "BrushScrollThumb", Rgba(0x96, 0x70, 0x4F, 0.45));
        SetBrush(r, "BrushScrollThumbHover", Rgba(0x74, 0x51, 0x3A, 0.72));
        SetBrush(r, "BrushScrollTrack", Colors.Transparent);
        SetBrush(r, "BrushTooltipBackground", isGlass ? Rgba(0x26, 0x18, 0x11, 0.93) : Rgb(0x24, 0x16, 0x10));
        SetBrush(r, "BrushToastBackground", isGlass ? Rgba(0x2A, 0x1B, 0x14, 0.92) : Rgb(0x33, 0x21, 0x1A));
        SetBrush(r, "BrushModalScrim", Rgba(0x21, 0x14, 0x0E, 0.34));
        SetBrush(r, "BrushAvatarText", Rgb(0x2E, 0x1D, 0x15));
        SetBrush(r, "BrushAvatarRing", isGlass ? Rgba(0xFF, 0xFF, 0xFF, 0.88) : Rgb(0xFF, 0xFA, 0xF1));
        SetBrush(r, "BrushCheckGlyph", Rgb(0xFF, 0xFC, 0xF7));
        SetBrush(r, "BrushLogoTileLight", Rgb(0xFF, 0xFA, 0xF1));
        SetBrush(r, "BrushSliderTrack", isGlass ? Rgba(0xC9, 0xAD, 0x89, 0.42) : Rgb(0xE9, 0xD8, 0xBE));
        SetBrush(r, "BrushSliderThumb", Rgb(0xFF, 0xFD, 0xFA));

        // Ambient glow radial orbs
        r["BrushAmbientOrbPrimary"] = MakeRadialGlow(Rgba(0xF6, 0xA6, 0x52, 0.28), Rgba(0xF6, 0xA6, 0x52, 0.0));
        r["BrushAmbientOrbSecondary"] = MakeRadialGlow(Rgba(0xF2, 0xC3, 0x8D, 0.24), Rgba(0xF2, 0xC3, 0x8D, 0.0));
        r["BrushAmbientOrbTertiary"] = MakeRadialGlow(Rgba(0xFF, 0xDF, 0xB8, 0.30), Rgba(0xFF, 0xDF, 0xB8, 0.0));

        // Shadows
        var shadowWarm = Rgb(0x3A, 0x26, 0x1A);
        r["ShadowCard"] = MakeShadow(shadowWarm, blur: isGlass ? 18 : 10, depth: isGlass ? 4 : 2, opacity: isGlass ? 0.065 : 0.035);
        r["ShadowSmall"] = MakeShadow(shadowWarm, blur: isGlass ? 14 : 8, depth: isGlass ? 3 : 2, opacity: isGlass ? 0.075 : 0.06);
        r["ShadowMedium"] = MakeShadow(shadowWarm, blur: 22, depth: 6, opacity: isGlass ? 0.14 : 0.10);
        r["ShadowHover"] = MakeShadow(shadowWarm, blur: 22, depth: 6, opacity: isGlass ? 0.11 : 0.09);
        r["ShadowMenu"] = MakeShadow(shadowWarm, blur: 26, depth: 8, opacity: 0.16);
        r["ShadowFocus"] = MakeShadow(Rgb(0xF0, 0x8A, 0x24), blur: 12, depth: 0, opacity: 0.38);
    }

    private static void ApplyDarkPalette(
        ResourceDictionary r,
        SurfaceMaterial material,
        bool isGlass,
        double g,
        bool hasWallpaper)
    {
        var wallpaperFactor = hasWallpaper ? -0.10 : 0d;
        var canvasAlpha = material switch
        {
            SurfaceMaterial.Solid => 1.0,
            SurfaceMaterial.Mica => Math.Clamp(g * 0.64 + wallpaperFactor, 0.32, 0.72),
            _ => Math.Clamp(g * 0.76 + wallpaperFactor, 0.40, 0.80)
        };
        var sidebarAlphaTop = material switch
        {
            SurfaceMaterial.Solid => 1.0,
            SurfaceMaterial.Mica => Math.Clamp(0.52 + g * 0.24 + wallpaperFactor * 0.5, 0.60, 0.84),
            _ => Math.Clamp(0.58 + g * 0.24 + wallpaperFactor * 0.5, 0.66, 0.88)
        };
        var sidebarAlphaBottom = material == SurfaceMaterial.Solid
            ? 1.0
            : Math.Clamp(sidebarAlphaTop + 0.05, 0.66, 0.92);

        var cardAlpha = isGlass ? Math.Clamp(g * 0.86, 0.48, 0.86) : 1.0;
        var softSurfaceAlpha = isGlass ? Math.Clamp(g * 0.74, 0.38, 0.78) : 1.0;
        var insetAlpha = isGlass ? Math.Clamp(g * 0.78, 0.42, 0.80) : 1.0;
        var borderAlpha = isGlass ? Math.Clamp(g * 0.74, 0.38, 0.78) : 1.0;
        var strongBorderAlpha = isGlass ? Math.Clamp(g * 0.82, 0.46, 0.86) : 1.0;

        // Window & canvas layers
        SetBrush(r, "BrushWindowSolid", Rgb(0x18, 0x10, 0x0C));
        SetBrush(r, "BrushCanvasOverlay", isGlass
            ? Rgba(0x1A, 0x11, 0x0D, canvasAlpha)
            : Rgb(0x18, 0x10, 0x0C));

        SetVerticalGradient(r, "SidebarGradient",
            Rgba(0x12, 0x0B, 0x08, sidebarAlphaTop),
            Rgba(0x17, 0x0F, 0x0B, sidebarAlphaBottom));

        r["BrushSidebarDivider"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xEA, 0xD4, 0.20)),
                (0.5, Rgba(0xFF, 0xE2, 0xC4, 0.11)),
                (1.0, Rgba(0xFF, 0xEA, 0xD4, 0.16)))
            : MakeSolid(Rgb(0x2F, 0x21, 0x19));

        r["BrushSidebarTopSheen"] = isGlass
            ? MakeDiagonalGradient(
                (0.0, Rgba(0xFF, 0xE8, 0xCF, 0.08)),
                (0.42, Rgba(0xFF, 0xE8, 0xCF, 0.015)),
                (1.0, Rgba(0xFF, 0xE8, 0xCF, 0.0)))
            : MakeSolid(Colors.Transparent);

        // Smoked cocoa surfaces
        SetBrush(r, "BrushCream50", isGlass ? Rgba(0x2D, 0x1F, 0x17, cardAlpha) : Rgb(0x24, 0x19, 0x13));
        SetBrush(r, "BrushCream100", isGlass ? Rgba(0x25, 0x19, 0x13, softSurfaceAlpha) : Rgb(0x1E, 0x14, 0x0F));
        SetBrush(r, "BrushCream200", isGlass ? Rgba(0x3B, 0x29, 0x20, insetAlpha) : Rgb(0x30, 0x22, 0x1A));
        SetBrush(r, "BrushCream300", isGlass ? Rgba(0x5E, 0x44, 0x35, borderAlpha) : Rgb(0x46, 0x32, 0x26));
        SetBrush(r, "BrushCream400", isGlass ? Rgba(0x82, 0x60, 0x4C, strongBorderAlpha) : Rgb(0x5F, 0x45, 0x36));

        // Luminous warm champagne specular borders
        r["BrushCardBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xEF, 0xDE, 0.28)),
                (0.28, Rgba(0xFF, 0xE2, 0xC4, 0.14)),
                (1.0, Rgba(0xFF, 0xD6, 0xAE, 0.09)))
            : MakeSolid(Rgb(0x3E, 0x2C, 0x22));

        r["BrushHeroBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xD2, 0xA6, 0.42)),
                (0.35, Rgba(0xF5, 0xA2, 0x54, 0.20)),
                (1.0, Rgba(0xF0, 0x8A, 0x24, 0.12)))
            : MakeSolid(Rgb(0x5C, 0x3A, 0x22));

        r["BrushInputBorder"] = isGlass
            ? MakeVerticalGradient(
                (0.0, Rgba(0xFF, 0xEB, 0xD6, 0.22)),
                (0.5, Rgba(0xFF, 0xDF, 0xBF, 0.15)),
                (1.0, Rgba(0xFF, 0xD4, 0xAA, 0.11)))
            : MakeSolid(Rgb(0x4A, 0x35, 0x29));

        SetBrush(r, "BrushPopupSurface", isGlass ? Rgba(0x28, 0x1B, 0x14, 0.94) : Rgb(0x26, 0x1A, 0x14));
        SetBrush(r, "BrushHeaderBar", isGlass ? Rgba(0x16, 0x0E, 0x0A, 0.20) : Colors.Transparent);
        SetBrush(r, "BrushHeaderDivider", isGlass ? Rgba(0xFF, 0xE5, 0xCA, 0.09) : Rgba(0xFF, 0xE5, 0xCA, 0.08));

        // Cocoa tokens adapted for dark legibility
        // BrushCocoa900 stays dark espresso because it renders text on bright orange accent pills.
        SetBrush(r, "BrushCocoa900", Rgb(0x1C, 0x11, 0x0B));
        SetBrush(r, "BrushCocoa800", Rgb(0x26, 0x18, 0x11));
        SetBrush(r, "BrushCocoa700", Rgb(0xF2, 0xE4, 0xD4));
        SetBrush(r, "BrushCocoa600", Rgb(0xDC, 0xC6, 0xB0));
        SetBrush(r, "BrushCocoa500", Rgb(0xC2, 0xA8, 0x8F));
        SetBrush(r, "BrushCocoa400", Rgb(0xA4, 0x89, 0x70));
        SetBrush(r, "BrushCocoa300", Rgb(0x7D, 0x66, 0x52));
        SetBrush(r, "BrushCocoa100", Rgb(0x3D, 0x2A, 0x20));

        // Glowing warm caramel-amber accents
        SetBrush(r, "BrushOrange100", isGlass ? Rgba(0xF4, 0x95, 0x35, 0.22) : Rgb(0x38, 0x24, 0x16));
        SetBrush(r, "BrushOrange200", isGlass ? Rgba(0xF4, 0x95, 0x35, 0.34) : Rgb(0x4C, 0x2F, 0x19));
        SetBrush(r, "BrushOrange300", Rgb(0xF8, 0xC0, 0x82));
        SetBrush(r, "BrushOrange400", Rgb(0xFA, 0xAC, 0x5D));
        SetBrush(r, "BrushOrange500", Rgb(0xF4, 0x95, 0x35));
        SetBrush(r, "BrushOrange600", Rgb(0xE0, 0x7B, 0x1B));
        SetBrush(r, "BrushOrange700", Rgb(0xFF, 0xC5, 0x84));

        r["BrushProgressIndeterminate"] = MakeHorizontalGradient(
            (0.0, Rgb(0xF8, 0xC0, 0x82)),
            (1.0, Rgb(0xF4, 0x95, 0x35)));

        var heroAlpha = isGlass ? Math.Clamp(g * 0.88, 0.56, 0.88) : 1.0;
        r["HeroGradient"] = MakeDiagonalGradient(
            (0.0, Rgba(0x4E, 0x30, 0x1A, heroAlpha)),
            (0.55, Rgba(0x2E, 0x1F, 0x17, heroAlpha)),
            (1.0, Rgba(0x3D, 0x26, 0x18, heroAlpha)));

        SetVerticalGradient(r, "PrimaryGradient", Rgb(0xFB, 0xB3, 0x66), Rgb(0xEC, 0x83, 0x1D));
        r["BrushPrimaryBorder"] = MakeVerticalGradient(
            (0.0, Rgba(0xFF, 0xEE, 0xD8, 0.68)),
            (1.0, Rgba(0xB8, 0x5E, 0x0A, 0.30)));

        // Semantic brushes (lifted for dark WCAG contrast)
        SetBrush(r, "BrushSuccess", Rgb(0x8E, 0xD4, 0x85));
        SetBrush(r, "BrushSuccessSoft", isGlass ? Rgba(0x4E, 0x8C, 0x46, 0.26) : Rgb(0x23, 0x35, 0x20));
        SetBrush(r, "BrushWarning", Rgb(0xF7, 0xCA, 0x72));
        SetBrush(r, "BrushWarningSoft", isGlass ? Rgba(0xC2, 0x86, 0x18, 0.26) : Rgb(0x38, 0x2A, 0x14));
        SetBrush(r, "BrushDanger", Rgb(0xF5, 0x91, 0x82));
        SetBrush(r, "BrushDangerFill", Rgb(0xC4, 0x47, 0x36));
        SetBrush(r, "BrushDangerSoft", isGlass ? Rgba(0xC9, 0x4B, 0x38, 0.27) : Rgb(0x3C, 0x20, 0x1B));
        SetBrush(r, "BrushDangerSoftHover", isGlass ? Rgba(0xC9, 0x4B, 0x38, 0.38) : Rgb(0x4B, 0x26, 0x20));
        SetBrush(r, "BrushDangerSoftPressed", isGlass ? Rgba(0xC9, 0x4B, 0x38, 0.48) : Rgb(0x5A, 0x2D, 0x25));
        SetBrush(r, "BrushDangerBorder", isGlass ? Rgba(0xE8, 0x7B, 0x6B, 0.45) : Rgb(0x6E, 0x39, 0x30));
        SetBrush(r, "BrushInfo", Rgb(0x82, 0xCA, 0xE8));
        SetBrush(r, "BrushInfoSoft", isGlass ? Rgba(0x3D, 0x7F, 0xA1, 0.26) : Rgb(0x1D, 0x2E, 0x38));

        // Typography & sidebar chrome
        SetBrush(r, "BrushTextPrimary", Rgb(0xFA, 0xF0, 0xE4));
        SetBrush(r, "BrushTextSecondary", Rgb(0xD1, 0xB9, 0xA2));
        SetBrush(r, "BrushTextTertiary", Rgb(0xA6, 0x8D, 0x77));
        SetBrush(r, "BrushTextOnDark", Rgb(0xFF, 0xF7, 0xEC));
        SetBrush(r, "BrushTextOnDarkSecondary", Rgba(0xFF, 0xF3, 0xE4, 0.74));
        SetBrush(r, "BrushSidebarText", Rgba(0xFF, 0xF3, 0xE4, 0.84));
        SetBrush(r, "BrushSidebarBrandSecondary", Rgba(0xFF, 0xEA, 0xD2, 0.56));
        SetBrush(r, "BrushSidebarHover", Rgba(0xFF, 0xEE, 0xDB, 0.11));
        SetBrush(r, "BrushSidebarSubtle", Rgba(0xFF, 0xEE, 0xDB, 0.07));
        SetBrush(r, "BrushSidebarCardBorder", Rgba(0xFF, 0xEB, 0xD4, 0.15));
        SetBrush(r, "BrushSidebarAvatarBg", Rgb(0x38, 0x24, 0x1A));

        // Caption strip (lives over right dark canvas)
        SetBrush(r, "BrushCaptionForeground", Rgb(0xEB, 0xD9, 0xC6));
        SetBrush(r, "BrushCaptionForegroundHover", Rgb(0xFF, 0xF7, 0xEC));
        SetBrush(r, "BrushCaptionHover", Rgba(0xFF, 0xEE, 0xDB, 0.11));
        SetBrush(r, "BrushCaptionIconMuted", Rgb(0xB5, 0x9C, 0x84));
        SetBrush(r, "BrushCaptionIconActive", Rgb(0xFB, 0xBE, 0x7E));

        // Control interaction tokens
        SetBrush(r, "BrushSurfaceHover", isGlass ? Rgba(0x3D, 0x2A, 0x20, Math.Clamp(cardAlpha + 0.12, 0.62, 0.92)) : Rgb(0x31, 0x23, 0x1A));
        SetBrush(r, "BrushSurfacePressed", isGlass ? Rgba(0x47, 0x31, 0x25, 0.84) : Rgb(0x3B, 0x2A, 0x20));
        SetBrush(r, "BrushBorderHover", Rgba(0xFA, 0xAE, 0x62, 0.72));
        SetBrush(r, "BrushBorderFocus", Rgb(0xF4, 0x95, 0x35));
        SetBrush(r, "BrushMenuHover", Rgba(0xF4, 0x95, 0x35, 0.24));
        SetBrush(r, "BrushMenuSelected", Rgba(0xF4, 0x95, 0x35, 0.36));
        SetBrush(r, "BrushMenuDisabledText", Rgb(0x87, 0x70, 0x5D));
        SetBrush(r, "BrushMenuDisabledIcon", Rgb(0x6E, 0x59, 0x48));
        SetBrush(r, "BrushMenuBadgeSurface", Rgba(0xFF, 0xE5, 0xCA, 0.14));
        SetBrush(r, "BrushMenuBorder", isGlass ? Rgba(0xFF, 0xE6, 0xCC, 0.16) : Rgb(0x46, 0x32, 0x26));
        SetBrush(r, "BrushScrollThumb", Rgba(0xD8, 0xBC, 0x9F, 0.38));
        SetBrush(r, "BrushScrollThumbHover", Rgba(0xEB, 0xD2, 0xB7, 0.66));
        SetBrush(r, "BrushScrollTrack", Colors.Transparent);
        SetBrush(r, "BrushTooltipBackground", isGlass ? Rgba(0x1E, 0x13, 0x0E, 0.95) : Rgb(0x12, 0x0B, 0x08));
        SetBrush(r, "BrushToastBackground", isGlass ? Rgba(0x28, 0x1B, 0x14, 0.94) : Rgb(0x2D, 0x1F, 0x17));
        SetBrush(r, "BrushModalScrim", Rgba(0x0B, 0x06, 0x04, 0.52));
        SetBrush(r, "BrushAvatarText", Rgb(0xFF, 0xE4, 0xC6));
        SetBrush(r, "BrushAvatarRing", Rgba(0xFF, 0xE8, 0xD0, 0.34));
        SetBrush(r, "BrushCheckGlyph", Rgb(0x1C, 0x11, 0x0B));
        SetBrush(r, "BrushLogoTileLight", Rgb(0xFF, 0xFA, 0xF1));
        SetBrush(r, "BrushSliderTrack", Rgba(0xFF, 0xE4, 0xC7, 0.18));
        SetBrush(r, "BrushSliderThumb", Rgb(0xFF, 0xF5, 0xE8));

        // Ambient glow radial orbs
        r["BrushAmbientOrbPrimary"] = MakeRadialGlow(Rgba(0xF4, 0x95, 0x35, 0.22), Rgba(0xF4, 0x95, 0x35, 0.0));
        r["BrushAmbientOrbSecondary"] = MakeRadialGlow(Rgba(0xD6, 0x7A, 0x2E, 0.16), Rgba(0xD6, 0x7A, 0x2E, 0.0));
        r["BrushAmbientOrbTertiary"] = MakeRadialGlow(Rgba(0xA6, 0x6F, 0x48, 0.14), Rgba(0xA6, 0x6F, 0x48, 0.0));

        // Shadows
        var shadowDeep = Rgb(0x08, 0x04, 0x02);
        r["ShadowCard"] = MakeShadow(shadowDeep, blur: isGlass ? 20 : 12, depth: isGlass ? 5 : 3, opacity: isGlass ? 0.26 : 0.18);
        r["ShadowSmall"] = MakeShadow(shadowDeep, blur: 14, depth: 3, opacity: 0.24);
        r["ShadowMedium"] = MakeShadow(shadowDeep, blur: 26, depth: 8, opacity: 0.36);
        r["ShadowHover"] = MakeShadow(shadowDeep, blur: 24, depth: 7, opacity: 0.34);
        r["ShadowMenu"] = MakeShadow(shadowDeep, blur: 28, depth: 8, opacity: 0.42);
        r["ShadowFocus"] = MakeShadow(Rgb(0xF4, 0x95, 0x35), blur: 14, depth: 0, opacity: 0.46);
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static Color Rgba(byte r, byte g, byte b, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(Math.Round(alpha * 255d), 0, 255), r, g, b);

    private static void SetBrush(ResourceDictionary resources, string key, Color color) =>
        resources[key] = MakeSolid(color);

    private static SolidColorBrush MakeSolid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static void SetVerticalGradient(ResourceDictionary resources, string key, Color top, Color bottom) =>
        resources[key] = MakeVerticalGradient((0.0, top), (1.0, bottom));

    private static LinearGradientBrush MakeVerticalGradient(params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (offset, color) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeHorizontalGradient(params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        foreach (var (offset, color) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeDiagonalGradient(params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (offset, color) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush MakeRadialGlow(Color center, Color edge)
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(center, 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(center.A * 0.42), center.R, center.G, center.B), 0.48));
        brush.GradientStops.Add(new GradientStop(edge, 1.0));
        brush.Freeze();
        return brush;
    }

    private static DropShadowEffect MakeShadow(Color color, double blur, double depth, double opacity)
    {
        var effect = new DropShadowEffect
        {
            Color = color,
            BlurRadius = blur,
            ShadowDepth = depth,
            Opacity = opacity,
            Direction = 270
        };
        effect.Freeze();
        return effect;
    }
}
