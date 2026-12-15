using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>Shared HTTPS transport with bounded waits, host health memory, retries, and verified file commits.</summary>
public sealed class DownloadTransport : IDisposable
{
    private static readonly TimeSpan HeaderTimeout = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan FirstByteTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ReadStallTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SlowWindow = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan HostFailureLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(1200), TimeSpan.FromSeconds(3)];
    private const long SlowMinimumBytesPerSecond = 64 * 1024;
    private const long SlowMeasurementMinimumBytes = 256 * 1024;
    private const long FallbackSlowMeasurementMinimumBytes = 64 * 1024;
    private const long LargeFileThreshold = 4 * 1024 * 1024;
    private const long ParallelRangeMinimumSize = 8 * 1024 * 1024;
    private const long ParallelRangeSegmentSize = 4 * 1024 * 1024;
    private const int MaximumParallelRanges = 4;
    private const int MaximumAttempts = 4;
    private static readonly SemaphoreSlim LogGate = new(1, 1);

    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failedHosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _logPath;

    public DownloadTransport(string? logPath = null)
        : this(CreateHttpHandler(), logPath)
    {
    }

    /// <summary>Creates the transport with a caller-provided handler, primarily for deterministic network tests.</summary>
    public DownloadTransport(HttpMessageHandler handler, string? logPath = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _logPath = logPath ?? LauncherPaths.DownloadLogPath;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ChocoMochaLauncher/0.1");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _http.DefaultRequestHeaders.Accept.ParseAdd("*/*;q=0.8");
    }

    public async Task<byte[]> GetBytesAsync(Uri uri, DownloadCategory category, DownloadPolicy policy, CancellationToken cancellationToken = default)
    {
        Exception? last = null;
        var candidates = GetCandidates(uri, category, policy);
        foreach (var candidate in candidates)
        {
            for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, candidate);
                    using var response = await SendHeadersAsync(request, candidate, cancellationToken);
                    var bytes = await ReadBodyAsync(response, candidate, cancellationToken, 64L * 1024 * 1024);
                    MarkHealthy(candidate);
                    return bytes;
                }
                catch (Exception exception) when (IsDownloadFailure(exception))
                {
                    if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
                    last = exception;
                    MarkFailed(candidate, exception);
                    if (ShouldTryNextSource(exception, attempt, candidates.Count)) break;
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                }
            }
        }
        throw new IOException($"无法从可用来源读取 {uri.Host}：{last?.Message}", last);
    }

    public async Task<string> GetTextAsync(Uri uri, DownloadCategory category, DownloadPolicy policy, CancellationToken cancellationToken = default)
    {
        var bytes = await GetBytesAsync(uri, category, policy, cancellationToken);
        return new System.Text.UTF8Encoding(false, true).GetString(bytes);
    }

    public async Task<byte[]> GetCachedBytesAsync(
        Uri uri,
        DownloadCategory category,
        DownloadPolicy policy,
        string cachePath,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        var metadataPath = cachePath + ".http.json";
        CachedResponse? cached = null;
        byte[]? cachedBytes = null;
        if (File.Exists(cachePath))
        {
            try
            {
                cachedBytes = await File.ReadAllBytesAsync(cachePath, cancellationToken);
                if (File.Exists(metadataPath))
                    cached = System.Text.Json.JsonSerializer.Deserialize<CachedResponse>(await File.ReadAllTextAsync(metadataPath, cancellationToken));
                if (cachedBytes.Length > 0 && DateTimeOffset.UtcNow - (cached?.StoredAt ?? File.GetLastWriteTimeUtc(cachePath)) < ttl)
                    return cachedBytes;
            }
            catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException) { }
        }

        Exception? last = null;
        var candidates = GetCandidates(uri, category, policy);
        foreach (var candidate in candidates)
        {
            for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, candidate);
                    if (candidate == uri && cached is not null)
                    {
                        if (EntityTagHeaderValue.TryParse(cached.ETag, out var etag)) request.Headers.IfNoneMatch.Add(etag);
                        if (DateTimeOffset.TryParse(cached.LastModified, out var modified)) request.Headers.IfModifiedSince = modified;
                    }

                    using var response = await SendHeadersAsync(request, candidate, cancellationToken, allowNotModified: true);
                    if (response.StatusCode == HttpStatusCode.NotModified && cachedBytes is not null) return cachedBytes;
                    var result = await ReadBodyAsync(response, candidate, cancellationToken, 8 * 1024 * 1024);
                    if (result.Length == 0) throw new InvalidDataException("远程清单为空。");
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                    await File.WriteAllBytesAsync(cachePath + ".tmp", result, cancellationToken);
                    File.Move(cachePath + ".tmp", cachePath, true);
                    var metadata = new CachedResponse
                    {
                        ETag = response.Headers.ETag?.ToString(),
                        LastModified = response.Content.Headers.LastModified?.ToString("O"),
                        StoredAt = DateTimeOffset.UtcNow
                    };
                    await File.WriteAllTextAsync(metadataPath + ".tmp", System.Text.Json.JsonSerializer.Serialize(metadata), cancellationToken);
                    File.Move(metadataPath + ".tmp", metadataPath, true);
                    MarkHealthy(candidate);
                    return result;
                }
                catch (Exception exception) when (IsDownloadFailure(exception))
                {
                    if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
                    last = exception;
                    MarkFailed(candidate, exception);
                    if (cachedBytes is not null) return cachedBytes;
                    if (ShouldTryNextSource(exception, attempt, candidates.Count)) break;
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                }
            }
        }
        throw new IOException($"无法获取版本清单，且没有可用的离线缓存：{last?.Message}", last);
    }

    public async Task DownloadFileAsync(
        Uri uri,
        DownloadCategory category,
        DownloadPolicy policy,
        string destination,
        string? expectedHash,
        long? expectedSize,
        Action<long, long?, string?>? progress,
        CancellationToken cancellationToken = default,
        bool overwrite = true,
        string expectedHashAlgorithm = "sha1")
    {
        ValidateHash(expectedHashAlgorithm, expectedHash);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination))
        {
            if (await IsValidExistingFileAsync(destination, expectedHashAlgorithm, expectedHash, expectedSize, cancellationToken))
            {
                progress?.Invoke(new FileInfo(destination).Length, expectedSize, "缓存");
                return;
            }
            if (!overwrite) throw new IOException($"目标文件已存在且内容不匹配：{destination}");
        }

        var partPath = destination + ".part";
        Exception? last = null;
        var candidates = GetCandidates(uri, category, policy);
        foreach (var candidate in candidates)
        {
            for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (await TryDownloadCurseForgeRangesAsync(candidate, partPath, expectedSize, progress,
                        candidates.Count > 1, cancellationToken))
                    {
                        await VerifyAndCommitAsync(partPath, destination, expectedHash, expectedHashAlgorithm,
                            expectedSize, overwrite, cancellationToken);
                        MarkHealthy(candidate);
                        return;
                    }

                    var existingLength = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
                    if (string.IsNullOrWhiteSpace(expectedHash) || (expectedSize is > 0 && existingLength >= expectedSize.Value))
                    {
                        if (existingLength > 0) File.Delete(partPath);
                        existingLength = 0;
                    }

                    using var request = new HttpRequestMessage(HttpMethod.Get, candidate);
                    if (existingLength > 0) request.Headers.Range = new RangeHeaderValue(existingLength, null);
                    using var response = await SendHeadersAsync(request, candidate, cancellationToken);
                    if (existingLength > 0)
                    {
                        if (response.StatusCode != HttpStatusCode.PartialContent)
                        {
                            File.Delete(partPath);
                            existingLength = 0;
                        }
                        else if (response.Content.Headers.ContentRange?.From != existingLength)
                        {
                            File.Delete(partPath);
                            throw new InvalidDataException("服务器返回的断点位置与本地临时文件不匹配。");
                        }
                    }
                    else if (response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From != 0)
                    {
                        throw new InvalidDataException("服务器返回了无法验证的部分文件。");
                    }

                    var total = response.Content.Headers.ContentRange?.Length
                        ?? (response.Content.Headers.ContentLength is long contentLength ? contentLength + existingLength : expectedSize);
                    await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
                    await using (var output = new FileStream(partPath, existingLength > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                    {
                        await CopyWithTimeoutsAsync(input, output, candidate, cancellationToken, total, existingLength,
                            (received, declared, source) => progress?.Invoke(received, declared, source),
                            expectedSize ?? total, int.MaxValue, candidates.Count > 1);
                        await output.FlushAsync(cancellationToken);
                    }

                    await VerifyAndCommitAsync(partPath, destination, expectedHash, expectedHashAlgorithm,
                        expectedSize, overwrite, cancellationToken);
                    MarkHealthy(candidate);
                    return;
                }
                catch (Exception exception) when (IsDownloadFailure(exception))
                {
                    if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
                    last = exception;
                    MarkFailed(candidate, exception);
                    if (exception is InvalidDataException)
                    {
                        TryDelete(partPath);
                        if (ShouldTryNextSource(exception, attempt, candidates.Count)) break;
                    }
                    else if (ShouldTryNextSource(exception, attempt, candidates.Count)) break;
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                }
            }
        }
        throw new IOException($"文件下载或校验失败：{last?.Message}", last);
    }

    private async Task<bool> TryDownloadCurseForgeRangesAsync(
        Uri candidate,
        string partPath,
        long? expectedSize,
        Action<long, long?, string?>? progress,
        bool hasFallbackCandidate,
        CancellationToken cancellationToken)
    {
        if (!DownloadEndpoints.IsCurseForgeFileUri(candidate)
            || expectedSize is > 0 and < ParallelRangeMinimumSize)
            return false;
        var totalSize = await ProbeCurseForgeRangeSizeAsync(candidate, expectedSize, cancellationToken);
        if (totalSize is not { } knownSize || knownSize < ParallelRangeMinimumSize)
            return false;

        var segmentCount = (int)Math.Min(MaximumParallelRanges, (knownSize - 1) / ParallelRangeSegmentSize + 1);
        var segmentSize = (knownSize - 1) / segmentCount + 1;
        var ranges = new List<(long Start, long End)>(segmentCount);
        for (long start = 0; start < knownSize; start += segmentSize)
            ranges.Add((start, Math.Min(knownSize - 1, start + segmentSize - 1)));

        Exception? failure = null;
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var measurementMinimumBytes = hasFallbackCandidate
            ? FallbackSlowMeasurementMinimumBytes
            : SlowMeasurementMinimumBytes;
        var rangeProgress = new RangeDownloadProgress(progress, SourceLabel(candidate), knownSize, measurementMinimumBytes);
        {
            await using var output = new FileStream(partPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None,
                1, FileOptions.Asynchronous | FileOptions.RandomAccess);
            output.SetLength(knownSize);

            async Task DownloadAndCaptureAsync((long Start, long End) range)
            {
                try
                {
                    await DownloadCurseForgeRangeAsync(candidate, output, knownSize, range.Start, range.End,
                        rangeProgress, linkedCancellation.Token);
                }
                catch (OperationCanceledException) when (linkedCancellation.IsCancellationRequested
                    && Volatile.Read(ref failure) is not null)
                {
                }
                catch (Exception exception)
                {
                    if (Interlocked.CompareExchange(ref failure, exception, null) is null)
                        linkedCancellation.Cancel();
                }
            }

            await Task.WhenAll(ranges.Select(DownloadAndCaptureAsync));
            if (Volatile.Read(ref failure) is null)
                await output.FlushAsync(cancellationToken);
        }

        if (Volatile.Read(ref failure) is { } rangeFailure)
        {
            TryDelete(partPath);
            if (rangeFailure is RangeNotSupportedException) return false;
            if (cancellationToken.IsCancellationRequested) throw new OperationCanceledException(cancellationToken);
            ExceptionDispatchInfo.Capture(rangeFailure).Throw();
        }

        return true;
    }

    private async Task<long?> ProbeCurseForgeRangeSizeAsync(Uri candidate, long? expectedSize, CancellationToken cancellationToken)
    {
        using var request = CreateRangeRequest(candidate, 0, 0);
        using var response = await SendHeadersAsync(request, candidate, cancellationToken);
        var range = response.Content.Headers.ContentRange;
        if (response.StatusCode != HttpStatusCode.PartialContent
            || range?.Unit != "bytes"
            || range.From != 0
            || range.To != 0
            || range.Length is not > 0
            || (expectedSize is > 0 && range.Length != expectedSize))
            return null;
        return range.Length.Value;
    }

    private async Task DownloadCurseForgeRangeAsync(
        Uri candidate,
        FileStream output,
        long totalSize,
        long start,
        long end,
        RangeDownloadProgress progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        var offset = start;
        for (var attempt = 0; offset <= end && attempt < MaximumAttempts; attempt++)
        {
            try
            {
                using var request = CreateRangeRequest(candidate, offset, end);
                using var response = await SendHeadersAsync(request, candidate, cancellationToken);
                ValidateRangeResponse(response, offset, end, totalSize);
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var firstByte = true;
                while (offset <= end)
                {
                    readTimeout.CancelAfter(firstByte ? FirstByteTimeout : ReadStallTimeout);
                    int count;
                    try { count = await input.ReadAsync(buffer.AsMemory(), readTimeout.Token); }
                    catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new SlowSourceException($"{candidate.Host} 分段读取超时。", exception);
                    }
                    finally { readTimeout.CancelAfter(Timeout.InfiniteTimeSpan); }

                    if (count == 0) throw new IOException($"{candidate.Host} 的文件分段提前结束。");
                    firstByte = false;
                    count = (int)Math.Min(count, end - offset + 1);
                    await RandomAccess.WriteAsync(output.SafeFileHandle, buffer.AsMemory(0, count), offset, cancellationToken);
                    offset += count;
                    progress.Add(count);
                }
            }
            catch (RangeNotSupportedException) { throw; }
            catch (SlowSourceException) { throw; }
            catch (HttpRequestException exception) when (exception.StatusCode is not null) { throw; }
            catch (InvalidDataException) { throw; }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception) when (IsDownloadFailure(exception))
            {
                if (attempt == MaximumAttempts - 1) throw;
                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
        }

        if (offset <= end) throw new IOException($"{candidate.Host} 的文件分段未完整下载。");
    }

    private static HttpRequestMessage CreateRangeRequest(Uri candidate, long start, long end)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, candidate);
        request.Version = HttpVersion.Version11;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        request.Headers.Range = new RangeHeaderValue(start, end);
        request.Headers.AcceptEncoding.Clear();
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        return request;
    }

    private static void ValidateRangeResponse(HttpResponseMessage response, long start, long end, long totalSize)
    {
        var range = response.Content.Headers.ContentRange;
        if (response.StatusCode != HttpStatusCode.PartialContent
            || range?.Unit != "bytes"
            || range.From != start
            || range.To != end
            || range.Length != totalSize)
            throw new RangeNotSupportedException("服务器返回的 Content-Range 与请求分段不一致。");

        var expectedLength = end - start + 1;
        if (response.Content.Headers.ContentLength is { } contentLength && contentLength != expectedLength)
            throw new InvalidDataException("服务器返回的分段大小与 Content-Range 不一致。");
    }

    private static async Task VerifyAndCommitAsync(
        string partPath,
        string destination,
        string? expectedHash,
        string expectedHashAlgorithm,
        long? expectedSize,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        var actualSize = new FileInfo(partPath).Length;
        if (expectedSize is > 0 && actualSize != expectedSize)
            throw new InvalidDataException($"文件大小不符：预期 {expectedSize}，实际 {actualSize} 字节。");
        if (!string.IsNullOrWhiteSpace(expectedHash))
        {
            await using var stream = File.OpenRead(partPath);
            var actual = await ComputeHashAsync(stream, expectedHashAlgorithm, cancellationToken);
            if (!actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{expectedHashAlgorithm.ToUpperInvariant()} 校验失败。");
        }

        File.Move(partPath, destination, overwrite);
    }

    private static HttpMessageHandler CreateHttpHandler() => new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    };

    private async Task<HttpResponseMessage> SendHeadersAsync(
        HttpRequestMessage request,
        Uri candidate,
        CancellationToken cancellationToken,
        bool allowNotModified = false)
    {
        var currentUri = candidate;
        for (var redirect = 0; redirect <= 5; redirect++)
        {
            using var outgoing = new HttpRequestMessage(request.Method, currentUri);
            foreach (var header in request.Headers)
                outgoing.Headers.TryAddWithoutValidation(header.Key, header.Value);
            using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            headerTimeout.CancelAfter(HeaderTimeout);
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new SlowSourceException($"{currentUri.Host} 在 2.5 秒内没有返回响应头。", exception);
            }

            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is not null)
            {
                if (redirect == 5)
                {
                    response.Dispose();
                    throw new HttpRequestException("下载源重定向次数超过 5 次。");
                }
                var nextUri = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(currentUri, response.Headers.Location);
                response.Dispose();
                if (nextUri.Scheme != Uri.UriSchemeHttps)
                    throw new HttpRequestException("下载源尝试跳转到非 HTTPS 地址，已阻止。");
                currentUri = nextUri;
                continue;
            }

            if ((allowNotModified && response.StatusCode == HttpStatusCode.NotModified) || response.IsSuccessStatusCode) return response;
            var status = response.StatusCode;
            response.Dispose();
            throw new HttpRequestException($"{currentUri.Host} 返回 HTTP {(int)status} ({status})。", null, status);
        }
        throw new HttpRequestException("下载源重定向次数超过 5 次。");
    }

    private async Task<byte[]> ReadBodyAsync(HttpResponseMessage response, Uri candidate, CancellationToken cancellationToken, long maximumBytes)
    {
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new MemoryStream();
        await CopyWithTimeoutsAsync(input, output, candidate, cancellationToken,
            response.Content.Headers.ContentLength, 0, null,
            response.Content.Headers.ContentLength, maximumBytes);
        return output.ToArray();
    }

    private async Task CopyWithTimeoutsAsync(
        Stream input,
        Stream output,
        Uri candidate,
        CancellationToken cancellationToken,
        long? total,
        long initialBytes,
        Action<long, long?, string?>? progress,
        long? expectedSize,
        long maximumBytes,
        bool measureSlowSourceForFallback = false)
    {
        var buffer = new byte[128 * 1024];
        var received = initialBytes;
        var firstByte = true;
        var measurementMinimumBytes = measureSlowSourceForFallback
            ? FallbackSlowMeasurementMinimumBytes
            : SlowMeasurementMinimumBytes;
        var measureSlowSource = measureSlowSourceForFallback
            || expectedSize is >= LargeFileThreshold
            || total is >= LargeFileThreshold;
        long windowStartBytes = 0;
        DateTimeOffset? windowStart = null;
        progress?.Invoke(received, total, SourceLabel(candidate));
        while (true)
        {
            var wait = firstByte ? FirstByteTimeout : ReadStallTimeout;
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readTimeout.CancelAfter(wait);
            int count;
            try { count = await input.ReadAsync(buffer.AsMemory(), readTimeout.Token); }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                var reason = firstByte ? "8 秒内没有收到首字节" : "读取停顿超过 15 秒";
                throw new SlowSourceException($"{candidate.Host} {reason}。", exception);
            }
            if (count == 0) break;
            firstByte = false;
            if (received + count - initialBytes > maximumBytes)
                throw new InvalidDataException("响应内容超过允许大小。");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            received += count;
            progress?.Invoke(received, total, SourceLabel(candidate));

            if (measureSlowSource)
            {
                if (windowStart is null)
                {
                    windowStartBytes = received;
                    windowStart = DateTimeOffset.UtcNow;
                }
                else if (DateTimeOffset.UtcNow - windowStart.Value >= SlowWindow)
                {
                    var elapsed = (DateTimeOffset.UtcNow - windowStart.Value).TotalSeconds;
                    var throughput = (received - windowStartBytes) / Math.Max(elapsed, 0.001);
                    if (received - initialBytes >= measurementMinimumBytes && throughput < SlowMinimumBytesPerSecond)
                        throw new SlowSourceException($"{candidate.Host} 连续 4 秒平均速度低于 64 KiB/s。", null);
                    windowStartBytes = received;
                    windowStart = DateTimeOffset.UtcNow;
                }
            }
        }
    }

    private IReadOnlyList<Uri> GetCandidates(Uri uri, DownloadCategory category, DownloadPolicy policy)
    {
        var candidates = DownloadEndpoints.Candidates(uri, category, policy);
        if (policy == DownloadPolicy.PreferOfficial || candidates.Count < 2) return candidates;
        return candidates.OrderBy(candidate => IsRecentlyFailed(candidate.Host) ? 1 : 0).ToArray();
    }

    private bool IsRecentlyFailed(string host)
    {
        if (!_failedHosts.TryGetValue(host, out var failedAt)) return false;
        if (DateTimeOffset.UtcNow - failedAt <= HostFailureLifetime) return true;
        _failedHosts.TryRemove(host, out _);
        return false;
    }

    private void MarkFailed(Uri candidate, Exception exception)
    {
        _failedHosts[candidate.Host] = DateTimeOffset.UtcNow;
        LogFailure(candidate, exception);
    }

    private void MarkHealthy(Uri candidate) => _failedHosts.TryRemove(candidate.Host, out _);

    private string SourceLabel(Uri candidate)
    {
        var mirrorHosts = new[]
        {
            DownloadEndpoints.BmclVersionManifest.Host,
            DownloadEndpoints.BmclAssets.Host,
            DownloadEndpoints.BmclLibraries.Host,
            DownloadEndpoints.BmclFabricMeta.Host,
            DownloadEndpoints.ModrinthMirror.Host,
            DownloadEndpoints.CurseForgeMirror.Host,
            DownloadEndpoints.ForgeCdnMirror.Host
        };
        if (mirrorHosts.Contains(candidate.Host, StringComparer.OrdinalIgnoreCase)) return $"镜像源 · {candidate.Host}";
        return IsRecentlyFailed(candidate.Host) ? $"官方源最近较慢 · {candidate.Host}" : $"官方源 · {candidate.Host}";
    }

    private static bool ShouldTryNextSource(Exception exception, int attempt, int candidateCount) =>
        candidateCount > 1 && (exception is SlowSourceException or InvalidDataException
            || exception is HttpRequestException { StatusCode: not null }
            || attempt >= MaximumAttempts - 1);

    private static bool IsDownloadFailure(Exception exception) =>
        exception is HttpRequestException or IOException or TaskCanceledException or InvalidDataException;

    private static Task DelayBeforeRetryAsync(int attempt, CancellationToken cancellationToken) =>
        attempt < RetryDelays.Length ? Task.Delay(RetryDelays[attempt], cancellationToken) : Task.CompletedTask;

    private static async Task<bool> IsValidExistingFileAsync(string path, string algorithm, string? expectedHash, long? expectedSize, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (expectedSize is > 0 && info.Length != expectedSize) return false;
        if (string.IsNullOrWhiteSpace(expectedHash)) return false;
        await using var stream = File.OpenRead(path);
        var actual = await ComputeHashAsync(stream, algorithm, cancellationToken);
        return actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateHash(string algorithm, string? expectedHash)
    {
        if (string.IsNullOrWhiteSpace(expectedHash)) return;
        var expectedLength = algorithm.ToLowerInvariant() switch { "sha1" => 40, "sha256" => 64, "sha512" => 128, "md5" => 32, _ => 0 };
        if (expectedLength == 0 || expectedHash.Length != expectedLength || !expectedHash.All(Uri.IsHexDigit))
            throw new InvalidDataException($"不支持或格式无效的 {algorithm} 校验值。");
    }

    private static async Task<string> ComputeHashAsync(Stream stream, string algorithm, CancellationToken cancellationToken)
    {
        var hash = algorithm.ToLowerInvariant() switch
        {
            "sha1" => await SHA1.HashDataAsync(stream, cancellationToken),
            "sha256" => await SHA256.HashDataAsync(stream, cancellationToken),
            "sha512" => await SHA512.HashDataAsync(stream, cancellationToken),
            "md5" => await MD5.HashDataAsync(stream, cancellationToken),
            _ => throw new InvalidDataException($"不支持 {algorithm} 校验算法。")
        };
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void LogFailure(Uri candidate, Exception exception)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await LogGate.WaitAsync();
                try
                {
                    var directory = Path.GetDirectoryName(_logPath) ?? LauncherPaths.LogsDirectory;
                    Directory.CreateDirectory(directory);
                    var safeAddress = $"{candidate.Scheme}://{candidate.Host}{candidate.AbsolutePath}";
                    var line = $"{DateTimeOffset.UtcNow:O}\t源失败\t{safeAddress}\t{exception.GetType().Name}: {exception.Message}{Environment.NewLine}";
                    await File.AppendAllTextAsync(_logPath, line);
                }
                finally { LogGate.Release(); }
            }
            catch (Exception logException) when (logException is IOException or UnauthorizedAccessException) { }
        });
    }

    private sealed class RangeDownloadProgress(
        Action<long, long?, string?>? callback,
        string source,
        long totalSize,
        long measurementMinimumBytes)
    {
        private readonly object _gate = new();
        private long _downloaded;
        private long _lastReported;
        private long _windowStartBytes;
        private DateTimeOffset _windowStartedAt = DateTimeOffset.UtcNow;

        public void Add(int count)
        {
            var downloaded = Interlocked.Add(ref _downloaded, count);
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                var elapsed = (now - _windowStartedAt).TotalSeconds;
                if (elapsed >= SlowWindow.TotalSeconds)
                {
                    var rate = (downloaded - _windowStartBytes) / Math.Max(elapsed, 0.001);
                    if (downloaded >= measurementMinimumBytes && rate < SlowMinimumBytesPerSecond)
                        throw new SlowSourceException($"{source} 连续 4 秒平均速度低于 64 KiB/s。", null);
                    _windowStartBytes = downloaded;
                    _windowStartedAt = now;
                }

                if (downloaded - _lastReported >= 128 * 1024 || downloaded == totalSize)
                {
                    _lastReported = downloaded;
                    callback?.Invoke(downloaded, totalSize, source);
                }
            }
        }
    }

    public void Dispose() => _http.Dispose();

    private sealed class CachedResponse
    {
        public string? ETag { get; set; }
        public string? LastModified { get; set; }
        public DateTimeOffset StoredAt { get; set; }
    }

    private sealed class RangeNotSupportedException(string message) : Exception(message);

    private sealed class SlowSourceException(string message, Exception? innerException) : IOException(message, innerException);
}
