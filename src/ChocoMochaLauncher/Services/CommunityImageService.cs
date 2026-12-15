using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace ChocoMochaLauncher.Services;

public sealed class CommunityImageService : IDisposable
{
    private const int MaximumBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan DiskLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan NegativeLifetime = TimeSpan.FromMinutes(10);
    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "cdn.modrinth.com", "media.forgecdn.net", "edge.forgecdn.net"
    };
    private readonly string _cacheDirectory;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _parallelism = new(6, 6);
    private readonly ConcurrentDictionary<string, BitmapSource> _memory = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _negative = new(StringComparer.Ordinal);

    public CommunityImageService(string cacheDirectory, HttpMessageHandler? handler = null)
    {
        _cacheDirectory = cacheDirectory;
        var transport = handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        };
        _http = new HttpClient(transport, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ChocoMochaLauncher/0.1");
        _http.DefaultRequestHeaders.Accept.ParseAdd("image/avif,image/webp,image/png,image/jpeg,image/*;q=0.8");
    }

    public async Task<BitmapSource?> GetAsync(string? url, int decodeSize, CancellationToken cancellationToken = default)
    {
        if (!TryNormalizeUrl(url, out var uri) || decodeSize is < 1 or > 1024) return null;
        var urlHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri))).ToLowerInvariant();
        var memoryKey = $"{urlHash}:{decodeSize}";
        if (_memory.TryGetValue(memoryKey, out var cached)) return cached;
        if (_negative.TryGetValue(urlHash, out var negativeUntil))
        {
            if (negativeUntil > DateTimeOffset.UtcNow) return null;
            _negative.TryRemove(urlHash, out _);
        }

        await _parallelism.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_memory.TryGetValue(memoryKey, out cached)) return cached;
            if (_negative.TryGetValue(urlHash, out negativeUntil) && negativeUntil > DateTimeOffset.UtcNow) return null;
            var cachePath = Path.Combine(_cacheDirectory, urlHash + ".bin");
            var bytes = await ReadDiskCacheAsync(cachePath, cancellationToken).ConfigureAwait(false);
            if (bytes is null)
            {
                bytes = await DownloadAsync(uri, cancellationToken).ConfigureAwait(false);
                if (bytes is null)
                {
                    _negative[urlHash] = DateTimeOffset.UtcNow + NegativeLifetime;
                    return null;
                }
                await WriteDiskCacheAsync(cachePath, bytes, cancellationToken).ConfigureAwait(false);
            }

            var bitmap = await Task.Run(() => Decode(bytes, decodeSize), cancellationToken).ConfigureAwait(false);
            if (bitmap is null)
            {
                _negative[urlHash] = DateTimeOffset.UtcNow + NegativeLifetime;
                return null;
            }
            _memory[memoryKey] = bitmap;
            return bitmap;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _negative[urlHash] = DateTimeOffset.UtcNow + NegativeLifetime;
            System.Diagnostics.Debug.WriteLine($"Community image failed from {uri.Host}: {exception.GetType().Name}");
            return null;
        }
        finally
        {
            _parallelism.Release();
        }
    }

    private async Task<byte[]?> DownloadAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        if (response.Content.Headers.ContentLength is > MaximumBytes) return null;
        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is null || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return null;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[32 * 1024];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (output.Length + read > MaximumBytes) return null;
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static BitmapSource? Decode(byte[] bytes, int size)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0
            || codec.Info.Width > 4096 || codec.Info.Height > 4096
            || (long)codec.Info.Width * codec.Info.Height > 4_194_304)
            return null;
        using var source = SKBitmap.Decode(data);
        if (source is null || source.Width <= 0 || source.Height <= 0) return null;
        using var result = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(result))
        {
            canvas.Clear(SKColors.Transparent);
            // Keep the complete source image. Using Max here made every
            // non-square community icon crop its left/right or top/bottom
            // half before WPF ever received the bitmap. The square canvas is
            // retained for a stable row layout; unused space stays transparent.
            var scale = Math.Min((double)size / source.Width, (double)size / source.Height);
            var width = (float)(source.Width * scale);
            var height = (float)(source.Height * scale);
            var destination = new SKRect((size - width) / 2, (size - height) / 2,
                (size + width) / 2, (size + height) / 2);
            canvas.DrawBitmap(source, destination, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        using var encoded = result.Encode(SKEncodedImageFormat.Png, 100);
        if (encoded is null) return null;
        using var stream = new MemoryStream(encoded.ToArray(), writable: false);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private async Task<byte[]?> ReadDiskCacheAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var info = new FileInfo(path);
            if (info.Length is <= 0 or > MaximumBytes || DateTimeOffset.UtcNow - info.LastWriteTimeUtc > DiskLifetime)
            {
                File.Delete(path);
                return null;
            }
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task WriteDiskCacheAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        var tempPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(_cacheDirectory);
            await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, path, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Community image cache write failed: {exception.Message}");
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); }
            catch (IOException) { }
        }
    }

    private static bool TryNormalizeUrl(string? value, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var candidate)
            || candidate.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(candidate.UserInfo)
            || !candidate.IsDefaultPort
            || IPAddress.TryParse(candidate.Host, out _)
            || !AllowedHosts.Any(host => candidate.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                || candidate.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase)))
            return false;
        uri = candidate;
        return true;
    }

    public void Dispose()
    {
        _http.Dispose();
        _parallelism.Dispose();
    }
}
