using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Controls;

public static class InstanceIconAssets
{
    private const string Prefix = "pack://application:,,,/ChocoMochaLauncher;component/Assets/Blocks/";
    private static readonly Dictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string AssetForLoader(string icon) => icon.Trim().ToLowerInvariant() switch
    {
        "forge" => "Anvil.png",
        "neoforge" => "NeoForge.png",
        "fabric" or "quilt" => "Fabric.png",
        "liteloader" => "Egg.png",
        "optifine" => "GrassPath.png",
        _ => "Grass.png"
    };

    public static string AssetForVersionKind(InstanceVersionKind kind) => kind switch
    {
        InstanceVersionKind.Snapshot => "CommandBlock.png",
        InstanceVersionKind.Old => "CobbleStone.png",
        InstanceVersionKind.AprilFools => "GoldBlock.png",
        _ => "Grass.png"
    };

    public static string ResolveAsset(MinecraftInstance instance, string icon) =>
        icon.Equals("vanilla", StringComparison.OrdinalIgnoreCase)
            ? AssetForVersionKind(instance.VersionKind)
            : AssetForLoader(icon);

    public static Image Create(string assetName, double size)
    {
        var image = new Image
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Source = GetSource(assetName)
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    public static Image CreateForInstance(MinecraftInstance instance, string icon, double size) =>
        Create(ResolveAsset(instance, icon), size);

    public static BitmapSource? GetSource(string assetName)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(assetName, out var cached)) return cached;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(Prefix + assetName, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.EndInit();
                bitmap.Freeze();
                Cache[assetName] = bitmap;
                return bitmap;
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Instance icon failed: {assetName}: {exception}");
                Cache[assetName] = null;
                return null;
            }
        }
    }
}
