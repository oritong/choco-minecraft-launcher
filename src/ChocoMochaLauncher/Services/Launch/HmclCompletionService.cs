/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's pre-launch completion pipeline (<c>GameLibrariesTask</c>, asset completion,
/// client jar check, embedded <c>HMCLTransformerDiscoveryService</c> extraction, and <c>GameVerificationFixTask</c>).
/// Uses Choco's existing <see cref="DownloadTransport"/> with mirror fallback and SHA-1 verification.
/// </summary>
public sealed class HmclCompletionService
{
    private const int MaxAssetConcurrency = 6;
    private const int MaxLibraryConcurrency = 4;

    private readonly DownloadTransport _transport;
    private readonly DownloadSettingsStore _downloadSettings;

    public HmclCompletionService(DownloadTransport transport, DownloadSettingsStore downloadSettings)
    {
        _transport = transport;
        _downloadSettings = downloadSettings;
    }

    public async Task EnsureCompleteAsync(
        ResolvedLaunchInstance instance,
        bool integrityCheck,
        Action<string, int, int>? reportProgress,
        CancellationToken cancellationToken)
    {
        var policy = _downloadSettings.Current.FileSource;
        var manifest = instance.LaunchManifest;
        var librariesDir = Path.Combine(instance.GameDirectory, "libraries");
        var assetsDir = Path.Combine(instance.GameDirectory, "assets");
        Directory.CreateDirectory(librariesDir);

        // 1. Client JAR check.
        var clientDownload = manifest.GetEffectiveClientDownload();
        if (await ShouldDownloadFileAsync(instance.PrimaryJarPath, clientDownload.Sha1, clientDownload.Size, integrityCheck, checkZip: true, cancellationToken))
        {
            if (TryCreateHttpsUri(clientDownload.Url, out var clientUri))
            {
                reportProgress?.Invoke($"正在下载客户端主程序 {Path.GetFileName(instance.PrimaryJarPath)}…", 0, 1);
                await _transport.DownloadFileAsync(clientUri, DownloadCategory.Files, policy, instance.PrimaryJarPath,
                    clientDownload.Sha1, clientDownload.Size, null, cancellationToken);
            }
            else if (!File.Exists(instance.PrimaryJarPath))
            {
                throw new FileNotFoundException($"缺少 Minecraft 客户端 JAR 且清单未提供有效下载地址：{instance.PrimaryJarPath}");
            }
        }

        // 2. Libraries + natives classifiers check (matching GameLibrariesTask).
        var applicableLibs = manifest.EffectiveLibraries.Where(l => l.AppliesToCurrentEnvironment()).ToList();
        var pendingLibs = new List<(HmclLibrary Library, string FilePath, HmclDownloadInfo Download)>();
        var checkedLibs = 0;

        foreach (var library in applicableLibs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            checkedLibs++;
            var targetPath = library.ResolveFilePath(librariesDir, instance.InstanceDirectory);

            // Embedded HMCLTransformerDiscoveryService for Forge + OptiFine on ModLauncher.
            if (library.Is("org.jackhuang.hmcl", "transformer-discovery-service"))
            {
                HmclEmbeddedAssets.ExtractIfNeeded(HmclEmbeddedAssets.TransformerDiscoveryServiceJar, targetPath);
                continue;
            }

            // HMCL GameLibrariesTask: Forge 1.20.4 (48.0.0–49.0.50) + OptiFine broken META-INF/mods.toml fix.
            if (string.Equals(library.GroupId, "optifine", StringComparison.Ordinal) && File.Exists(targetPath)
                && applicableLibs.Any(it => it.Is("optifine", "OptiFine") && it.Version.StartsWith("1.20.4_", StringComparison.Ordinal)))
            {
                var forgeVersion = instance.Analyzer.GetVersion(HmclComponentType.Forge);
                if (!string.IsNullOrWhiteSpace(forgeVersion) && HmclVersionNumber.IsBetween(forgeVersion, "48.0.0", "49.0.50"))
                    TryDeleteZipEntry(targetPath, "META-INF/mods.toml");
            }

            // Local-hint libraries live inside versions/<id>/libraries and are not downloaded from Maven.
            if (string.Equals(library.Hint, "local", StringComparison.Ordinal))
                continue;

            var downloadInfo = library.GetEffectiveDownloadInfo();
            var isJar = targetPath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
            var needDownload = await ShouldDownloadFileAsync(targetPath, downloadInfo.Sha1, downloadInfo.Size, integrityCheck, checkZip: isJar, cancellationToken, library.Checksums);
            if (!needDownload) continue;

            if (library.IsExplicitlyEmptyDownloadUrl())
            {
                if (!File.Exists(targetPath))
                    throw new FileNotFoundException($"缺少本地生成的依赖库（无下载地址，可能需要重新安装加载器）：{library.Name} ({targetPath})");
                continue;
            }

            if (string.Equals(library.GroupId, "optifine", StringComparison.Ordinal) && !library.HasExplicitDownloadUrl())
                continue;

            if (TryCreateHttpsUri(downloadInfo.Url, out _))
                pendingLibs.Add((library, targetPath, downloadInfo));
            else if (!File.Exists(targetPath))
                throw new FileNotFoundException($"缺少依赖库且无有效 HTTPS 下载地址：{library.Name}");
        }

        if (pendingLibs.Count > 0)
        {
            var done = 0;
            using var sem = new SemaphoreSlim(MaxLibraryConcurrency, MaxLibraryConcurrency);
            var tasks = pendingLibs.Select(async item =>
            {
                await sem.WaitAsync(cancellationToken);
                try
                {
                    var uri = new Uri(item.Download.Url!, UriKind.Absolute);
                    await _transport.DownloadFileAsync(uri, DownloadCategory.Files, policy, item.FilePath,
                        item.Download.Sha1, item.Download.Size, null, cancellationToken);
                    var current = Interlocked.Increment(ref done);
                    reportProgress?.Invoke($"正在补全依赖库 ({current}/{pendingLibs.Count})：{item.Library.Artifact.FileName}", current, pendingLibs.Count);
                }
                finally { sem.Release(); }
            }).ToArray();
            await Task.WhenAll(tasks);
        }

        // 3. Asset index + objects check.
        var assetIndexInfo = manifest.GetEffectiveAssetIndex();
        var indexPath = Path.Combine(assetsDir, "indexes", assetIndexInfo.Id + ".json");
        if (await ShouldDownloadFileAsync(indexPath, assetIndexInfo.Sha1, assetIndexInfo.Size, integrityCheck, checkZip: false, cancellationToken))
        {
            if (TryCreateHttpsUri(assetIndexInfo.Url, out var indexUri))
            {
                reportProgress?.Invoke($"正在下载资源索引 {assetIndexInfo.Id}.json…", 0, 1);
                await _transport.DownloadFileAsync(indexUri, DownloadCategory.Files, policy, indexPath,
                    assetIndexInfo.Sha1, assetIndexInfo.Size, null, cancellationToken);
            }
        }

        if (File.Exists(indexPath))
        {
            var missingAssets = await FindMissingAssetsAsync(indexPath, assetsDir, integrityCheck, cancellationToken);
            if (missingAssets.Count > 0)
            {
                var done = 0;
                reportProgress?.Invoke($"正在补全游戏资源 (0/{missingAssets.Count})…", 0, missingAssets.Count);
                using var sem = new SemaphoreSlim(MaxAssetConcurrency, MaxAssetConcurrency);
                var tasks = missingAssets.Select(async asset =>
                {
                    await sem.WaitAsync(cancellationToken);
                    try
                    {
                        var prefix = asset.Hash[..2];
                        var dest = Path.Combine(assetsDir, "objects", prefix, asset.Hash);
                        var uri = new Uri(DownloadEndpoints.MojangAssets, $"{prefix}/{asset.Hash}");
                        await _transport.DownloadFileAsync(uri, DownloadCategory.Files, policy, dest,
                            asset.Hash, asset.Size, null, cancellationToken);
                        var current = Interlocked.Increment(ref done);
                        if (current == missingAssets.Count || current % 10 == 0 || missingAssets.Count <= 20)
                            reportProgress?.Invoke($"正在补全游戏资源 ({current}/{missingAssets.Count})…", current, missingAssets.Count);
                    }
                    finally { sem.Release(); }
                }).ToArray();
                await Task.WhenAll(tasks);
            }
        }

        // 4. Pre-1.6 Forge signature cleanup (GameVerificationFixTask).
        ApplyLegacyForgeSignatureFix(instance);
    }

    public static void ApplyLegacyForgeSignatureFix(ResolvedLaunchInstance instance)
    {
        if (string.IsNullOrWhiteSpace(instance.DetectedGameVersion)) return;
        if (HmclGameVersion.Compare(instance.DetectedGameVersion, "1.6") >= 0) return;
        if (!instance.Analyzer.Has(HmclComponentType.Forge)) return;
        if (!File.Exists(instance.PrimaryJarPath)) return;

        TryDeleteZipEntry(instance.PrimaryJarPath, "META-INF/MOJANG_C.DSA");
        TryDeleteZipEntry(instance.PrimaryJarPath, "META-INF/MOJANG_C.SF");
    }

    private static async Task<List<(string Hash, long? Size)>> FindMissingAssetsAsync(
        string indexPath,
        string assetsDir,
        bool integrityCheck,
        CancellationToken cancellationToken)
    {
        var missing = new List<(string Hash, long? Size)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(indexPath, cancellationToken));
        if (!doc.RootElement.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object)
            return missing;

        var count = 0;
        foreach (var prop in objects.EnumerateObject())
        {
            if (++count > 100_000) throw new InvalidDataException("资源索引条目过多。");
            if (prop.Value.ValueKind != JsonValueKind.Object) continue;
            if (!prop.Value.TryGetProperty("hash", out var hEl) || hEl.ValueKind != JsonValueKind.String) continue;
            var hash = hEl.GetString();
            if (string.IsNullOrWhiteSpace(hash) || hash.Length != 40 || !hash.All(Uri.IsHexDigit)) continue;
            if (!seen.Add(hash)) continue;
            long? size = prop.Value.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out var sv) ? sv : null;

            var dest = Path.Combine(assetsDir, "objects", hash[..2], hash);
            if (!File.Exists(dest))
            {
                missing.Add((hash, size));
            }
            else if (integrityCheck)
            {
                if (await ShouldDownloadFileAsync(dest, hash, size, integrityCheck: true, checkZip: false, cancellationToken))
                    missing.Add((hash, size));
            }
        }
        return missing;
    }

    private static async Task<bool> ShouldDownloadFileAsync(
        string path,
        string? sha1,
        long? size,
        bool integrityCheck,
        bool checkZip,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? allowedChecksums = null)
    {
        if (!File.Exists(path)) return true;
        if (!integrityCheck) return false;

        try
        {
            var info = new FileInfo(path);
            if (size is > 0 && info.Length != size.Value) return true;

            if (!string.IsNullOrWhiteSpace(sha1))
            {
                var actual = await ComputeSha1Async(path, cancellationToken);
                if (!string.Equals(actual, sha1, StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (allowedChecksums is { Count: > 0 })
            {
                var actual = await ComputeSha1Async(path, cancellationToken);
                if (!allowedChecksums.Any(c => string.Equals(c, actual, StringComparison.OrdinalIgnoreCase))) return true;
            }

            if (checkZip && !IsValidZip(path)) return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return false;
    }

    private static async Task<string> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA1.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool IsValidZip(string path)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            _ = archive.Entries.Count;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return false;
        }
    }

    private static void TryDeleteZipEntry(string zipPath, string entryPath)
    {
        try
        {
            using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Update);
            var entry = archive.GetEntry(entryPath);
            entry?.Delete();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException) { }
    }

    private static readonly HashSet<string> UpgradeableHttpHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "libraries.minecraft.net",
        "resources.download.minecraft.net",
        "launchermeta.mojang.com",
        "maven.minecraftforge.net",
        "files.minecraftforge.net",
        "maven.neoforged.net",
        "maven.fabricmc.net",
        "maven.quiltmc.org",
        "dl.liteloader.com",
        "repo1.maven.org",
        "bmclapi2.bangbang93.com"
    };

    private static bool TryCreateHttpsUri(string? raw, out Uri uri)
    {
        if (!string.IsNullOrWhiteSpace(raw) && Uri.TryCreate(raw, UriKind.Absolute, out var parsed))
        {
            if (parsed.Scheme == Uri.UriSchemeHttps)
            {
                uri = parsed;
                return true;
            }
            if (parsed.Scheme == Uri.UriSchemeHttp && UpgradeableHttpHosts.Contains(parsed.Host))
            {
                uri = new UriBuilder(parsed) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
                return true;
            }
        }
        uri = null!;
        return false;
    }
}
