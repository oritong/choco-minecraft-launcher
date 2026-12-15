using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace ChocoMochaLauncher.Services;

public sealed record WallpaperLoadResult(
    BitmapSource? Bitmap,
    string? ErrorMessage);

public static class BackdropImageService
{
    private const long MaxFileBytes = 32L * 1024 * 1024;
    private const int MaxSourceDimension = 8192;

    private static readonly Lazy<BitmapSource> CachedNoiseTile = new(CreateNoiseTile);
    private static readonly object CacheLock = new();
    private static string? _cachedKey;
    private static BitmapSource? _cachedWallpaper;

    public static BitmapSource GetNoiseTile() => CachedNoiseTile.Value;

    public static void ClearCache()
    {
        lock (CacheLock)
        {
            _cachedKey = null;
            _cachedWallpaper = null;
        }
    }

    public static async Task<WallpaperLoadResult> LoadBlurredWallpaperAsync(
        string? imagePath,
        double blurRadius,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return new WallpaperLoadResult(null, null);

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(imagePath.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new WallpaperLoadResult(null, "背景图路径无效。");
        }

        if (!File.Exists(fullPath))
            return new WallpaperLoadResult(null, "找不到所选背景图文件，可能已被移动或删除。");

        var info = new FileInfo(fullPath);
        if (info.Length == 0)
            return new WallpaperLoadResult(null, "背景图文件为空。");
        if (info.Length > MaxFileBytes)
            return new WallpaperLoadResult(null, "背景图文件过大（上限 32 MB）。");

        var clampedBlur = Math.Clamp(Math.Round(blurRadius, 1), 0d, 48d);
        var cacheKey = $"{fullPath}|{info.LastWriteTimeUtc.Ticks}|{clampedBlur:F1}";
        lock (CacheLock)
        {
            if (string.Equals(_cachedKey, cacheKey, StringComparison.OrdinalIgnoreCase) && _cachedWallpaper is not null)
                return new WallpaperLoadResult(_cachedWallpaper, null);
        }

        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var bytes = File.ReadAllBytes(fullPath);
                cancellationToken.ThrowIfCancellationRequested();
                var bitmap = DecodeAndBlur(bytes, clampedBlur, cancellationToken);
                if (bitmap is null)
                    return new WallpaperLoadResult(null, "无法解码该图片，请换用 PNG、JPG、WebP 或 BMP 格式。");

                lock (CacheLock)
                {
                    _cachedKey = cacheKey;
                    _cachedWallpaper = bitmap;
                }
                return new WallpaperLoadResult(bitmap, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return new WallpaperLoadResult(null, $"读取背景图失败：{ex.Message}");
            }
        }, cancellationToken);
    }

    private static BitmapSource? DecodeAndBlur(byte[] bytes, double blurRadius, CancellationToken cancellationToken)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0
            || codec.Info.Width > MaxSourceDimension || codec.Info.Height > MaxSourceDimension)
            return null;

        using var source = SKBitmap.Decode(data);
        if (source is null || source.Width <= 0 || source.Height <= 0)
            return null;

        cancellationToken.ThrowIfCancellationRequested();

        // Downscale aggressively when blur is strong: visually indistinguishable and much faster.
        var maxEdge = blurRadius >= 18 ? 960 : blurRadius >= 8 ? 1280 : 1920;
        var longest = Math.Max(source.Width, source.Height);
        var scale = longest > maxEdge ? (double)maxEdge / longest : 1d;
        var targetWidth = Math.Max(1, (int)Math.Round(source.Width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(source.Height * scale));

        using var scaled = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var scaleCanvas = new SKCanvas(scaled))
        {
            scaleCanvas.Clear(SKColors.Transparent);
            scaleCanvas.DrawBitmap(
                source,
                new SKRect(0, 0, targetWidth, targetHeight),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        cancellationToken.ThrowIfCancellationRequested();

        SKBitmap output;
        if (blurRadius <= 0.2)
        {
            output = scaled;
            return ToFrozenBitmapSource(output);
        }

        // Convert visual px radius (against a ~1600px reference canvas) to sigma on the scaled buffer.
        var sigma = (float)(blurRadius * 0.65 * (targetWidth / Math.Max(1280d, targetWidth)));
        sigma = Math.Clamp(sigma, 0.4f, 40f);

        using var blurred = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var blurCanvas = new SKCanvas(blurred))
        using (var image = SKImage.FromBitmap(scaled))
        using (var filter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp))
        using (var paint = new SKPaint { ImageFilter = filter, IsAntialias = true })
        {
            blurCanvas.Clear(SKColors.Transparent);
            blurCanvas.DrawImage(image, new SKPoint(0, 0), new SKSamplingOptions(SKFilterMode.Linear), paint);
        }

        return ToFrozenBitmapSource(blurred);
    }

    private static BitmapSource CreateNoiseTile()
    {
        const int size = 128;
        var pixels = new byte[size * size * 4];
        var state = 0xC0C0A5A5u;
        for (var i = 0; i < size * size; i++)
        {
            // Fast deterministic xorshift32 monochrome micro-grain for frosted-glass texture.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var grain = (byte)(state & 0xFF);
            var alpha = (byte)(96 + ((state >> 8) & 0x7F));
            var premul = (byte)((grain * alpha) / 255);
            var offset = i * 4;
            pixels[offset] = premul;
            pixels[offset + 1] = premul;
            pixels[offset + 2] = premul;
            pixels[offset + 3] = alpha;
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource ToFrozenBitmapSource(SKBitmap bitmap)
    {
        var stride = bitmap.RowBytes;
        var byteCount = stride * bitmap.Height;
        var buffer = new byte[byteCount];
        Marshal.Copy(bitmap.GetPixels(), buffer, 0, byteCount);
        var source = BitmapSource.Create(
            bitmap.Width,
            bitmap.Height,
            96,
            96,
            PixelFormats.Pbgra32,
            null,
            buffer,
            stride);
        source.Freeze();
        return source;
    }
}
