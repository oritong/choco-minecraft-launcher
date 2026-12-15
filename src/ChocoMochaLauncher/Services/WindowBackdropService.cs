using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using ChocoMochaLauncher.Models;
using Microsoft.Win32;

namespace ChocoMochaLauncher.Services;

public sealed record BackdropApplyResult(
    bool IsNativeBackdropActive,
    SurfaceMaterial AppliedMaterial,
    string StatusText);

public static class WindowBackdropService
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;

    private const int DwmwcpRound = 2;

    private const int DwmsbtNone = 1;
    private const int DwmsbtMainWindow = 2;      // Mica
    private const int DwmsbtTransientWindow = 3; // Acrylic
    private const int DwmsbtTabbedWindow = 4;    // Mica Alt

    private const int WcaAccentPolicy = 19;
    private const int AccentDisabled = 0;
    private const int AccentEnableAcrylicBlurBehind = 4;

    private static readonly int OsBuild = Environment.OSVersion.Version.Major >= 10
        ? Environment.OSVersion.Version.Build
        : 0;

    public static bool SupportsWin11SystemBackdrop => OsBuild >= 22621;
    public static bool SupportsWin11Corners => OsBuild >= 22000;
    public static bool SupportsWin10Acrylic => OsBuild >= 17763 && OsBuild < 22621;

    public static bool ResolveIsDarkTheme(LauncherThemeMode mode) => mode switch
    {
        LauncherThemeMode.Dark => true,
        LauncherThemeMode.Light => false,
        LauncherThemeMode.System => !ReadSystemAppsUseLightTheme(),
        _ => false
    };

    public static bool IsSystemTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("EnableTransparency");
            return value is not int flag || flag != 0;
        }
        catch
        {
            return true;
        }
    }

    public static BackdropApplyResult Apply(Window window, SurfaceMaterial material, bool isDark, Color solidBackgroundColor)
    {
        ArgumentNullException.ThrowIfNull(window);

        var handle = new WindowInteropHelper(window).Handle;
        var chrome = WindowChrome.GetWindowChrome(window);
        var source = handle != IntPtr.Zero ? HwndSource.FromHwnd(handle) : null;
        var transparencyEnabled = IsSystemTransparencyEnabled();

        if (handle != IntPtr.Zero)
        {
            ApplyImmersiveDarkMode(handle, isDark);
            if (SupportsWin11Corners)
            {
                var corner = DwmwcpRound;
                _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));
            }
        }

        if (material == SurfaceMaterial.Solid)
        {
            ResetNativeBackdrop(handle, chrome, window, source, solidBackgroundColor);
            return new BackdropApplyResult(false, SurfaceMaterial.Solid, "已启用经典纯色（不透明）");
        }

        if (handle == IntPtr.Zero)
        {
            // Window handle is not created yet; prepare background so the first frame avoids flash.
            var willUseNative = transparencyEnabled && (SupportsWin11SystemBackdrop || (SupportsWin10Acrylic && material == SurfaceMaterial.Acrylic));
            if (willUseNative)
            {
                window.Background = Brushes.Transparent;
                if (chrome is not null) chrome.GlassFrameThickness = new Thickness(0, 0, 0, ExtendedGlassBottomDip);
            }
            else
            {
                var fallbackBrush = new SolidColorBrush(solidBackgroundColor);
                fallbackBrush.Freeze();
                window.Background = fallbackBrush;
                if (chrome is not null) chrome.GlassFrameThickness = new Thickness(0);
            }
            return new BackdropApplyResult(willUseNative, material, DescribeStatus(material, willUseNative, transparencyEnabled));
        }

        if (!transparencyEnabled)
        {
            ResetNativeBackdrop(handle, chrome, window, source, solidBackgroundColor);
            return new BackdropApplyResult(false, material, "Windows 系统透明效果已关闭，已自动切换为柔雾内透层");
        }

        if (SupportsWin11SystemBackdrop)
        {
            var requested = material == SurfaceMaterial.Acrylic ? DwmsbtTransientWindow : DwmsbtTabbedWindow;
            var hr = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref requested, sizeof(int));
            if (hr != 0 && material == SurfaceMaterial.Mica)
            {
                var micaFallback = DwmsbtMainWindow;
                hr = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref micaFallback, sizeof(int));
            }

            if (hr == 0)
            {
                EnableExtendedGlassFrame(handle, chrome, window, source);
                return new BackdropApplyResult(true, material, DescribeStatus(material, true, true));
            }
        }
        else if (SupportsWin10Acrylic && material == SurfaceMaterial.Acrylic)
        {
            if (TrySetWin10Acrylic(handle, isDark))
            {
                EnableExtendedGlassFrame(handle, chrome, window, source);
                return new BackdropApplyResult(true, SurfaceMaterial.Acrylic, "Windows 10 亚克力毛玻璃已启用");
            }
        }

        ResetNativeBackdrop(handle, chrome, window, source, solidBackgroundColor);
        return new BackdropApplyResult(false, material, DescribeStatus(material, false, transparencyEnabled));
    }

    private static string DescribeStatus(SurfaceMaterial material, bool isNativeActive, bool transparencyEnabled)
    {
        if (material == SurfaceMaterial.Solid)
            return "已启用经典纯色（不透明）";
        if (!transparencyEnabled)
            return "Windows 系统透明效果已关闭，已自动切换为柔雾内透层";
        if (isNativeActive)
        {
            return material switch
            {
                SurfaceMaterial.Acrylic when SupportsWin11SystemBackdrop => "Windows 11 原生 DWM 亚克力已启用",
                SurfaceMaterial.Acrylic => "Windows 10 亚克力毛玻璃已启用",
                SurfaceMaterial.Mica => "Windows 11 原生 DWM 云母（Mica Alt）已启用",
                _ => "原生毛玻璃已启用"
            };
        }

        return "当前系统不支持该原生材质，已使用柔雾氛围玻璃兜底";
    }

    // Extending only from the bottom edge covers the whole window with native Mica/Acrylic
    // while keeping Top=0 so Win11 DWM never paints ghost native caption glyphs behind our custom title buttons
    // (and without stripping WS_SYSMENU, preserving Alt+Space and native frame transitions).
    private const double ExtendedGlassBottomDip = 8192d;
    private const int ExtendedGlassBottomPx = 16384;

    private static void EnableExtendedGlassFrame(IntPtr handle, WindowChrome? chrome, Window window, HwndSource? source)
    {
        window.Background = Brushes.Transparent;
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        if (chrome is not null)
            chrome.GlassFrameThickness = new Thickness(0, 0, 0, ExtendedGlassBottomDip);
        var margins = new Margins { Left = 0, Right = 0, Top = 0, Bottom = ExtendedGlassBottomPx };
        _ = DwmExtendFrameIntoClientArea(handle, ref margins);
    }

    private static void ResetNativeBackdrop(IntPtr handle, WindowChrome? chrome, Window window, HwndSource? source, Color solidBackgroundColor)
    {
        if (handle != IntPtr.Zero)
        {
            if (SupportsWin11SystemBackdrop)
            {
                var none = DwmsbtNone;
                _ = DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref none, sizeof(int));
            }
            else if (SupportsWin10Acrylic)
            {
                _ = TryDisableWin10Accent(handle);
            }

            var zero = new Margins();
            _ = DwmExtendFrameIntoClientArea(handle, ref zero);
        }

        if (chrome is not null)
            chrome.GlassFrameThickness = new Thickness(0);

        var solid = new SolidColorBrush(solidBackgroundColor);
        solid.Freeze();
        window.Background = solid;
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = solidBackgroundColor;
    }

    private static void ApplyImmersiveDarkMode(IntPtr handle, bool isDark)
    {
        if (OsBuild < 17763) return;
        var attribute = OsBuild >= 18985 ? DwmwaUseImmersiveDarkMode : DwmwaUseImmersiveDarkModeBefore20H1;
        var value = isDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
    }

    private static bool ReadSystemAppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is not int flag || flag != 0;
        }
        catch
        {
            return true;
        }
    }

    private static bool TrySetWin10Acrylic(IntPtr handle, bool isDark)
    {
        // ABGR color format: very subtle tint so our WPF glass layers stay in full control.
        var gradientColor = isDark ? 0x2610141Au : 0x26EBF4FCu;
        return TrySetAccentPolicy(handle, new AccentPolicy
        {
            AccentState = AccentEnableAcrylicBlurBehind,
            AccentFlags = 2,
            GradientColor = gradientColor
        });
    }

    private static bool TryDisableWin10Accent(IntPtr handle) =>
        TrySetAccentPolicy(handle, new AccentPolicy { AccentState = AccentDisabled });

    private static bool TrySetAccentPolicy(IntPtr handle, AccentPolicy policy)
    {
        var size = Marshal.SizeOf<AccentPolicy>();
        var pointer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, pointer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = pointer,
                SizeOfData = size
            };
            return SetWindowCompositionAttribute(handle, ref data) != 0;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins pMarInset);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
}
