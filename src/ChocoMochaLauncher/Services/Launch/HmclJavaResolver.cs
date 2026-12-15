/*
 * Ported from Hello Minecraft! Launcher (HMCL / HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.IO;
using System.Runtime.InteropServices;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services.Java;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's <c>HMCLGameRepository.getAutoAllocatedMemory</c> and Windows physical RAM query.
/// </summary>
public static class HmclSystemMemory
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public static (long TotalBytes, long AvailableBytes) QueryPhysicalMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref status))
        {
            return ((long)Math.Min(status.TotalPhys, long.MaxValue),
                (long)Math.Min(status.AvailPhys, long.MaxValue));
        }
        var total = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        return (total, total / 2);
    }

    /// <summary>
    /// Exact formula from <c>HMCLGameRepository.getAutoAllocatedMemory(long available, Platform platform)</c>.
    /// </summary>
    public static long GetAutoAllocatedMemoryBytes(long availableBytes, bool is32BitJava)
    {
        if (availableBytes <= 0) return 512L * 1024 * 1024;
        const long reserve = 512L * 1024 * 1024;
        var usable = availableBytes - reserve;
        if (usable <= 0) return availableBytes;

        const long threshold = 8L * 1024 * 1024 * 1024; // 8 GiB
        long suggested = usable <= threshold
            ? (long)(usable * 0.8)
            : Math.Min(
                (long)(threshold * 0.8 + (usable - threshold) * 0.2),
                16L * 1024 * 1024 * 1024);

        return is32BitJava ? Math.Min(suggested, 768L * 1024 * 1024) : suggested;
    }

    public static int GetAutoAllocatedMemoryMb(bool is32BitJava)
    {
        var (_, available) = QueryPhysicalMemory();
        var mb = (int)(GetAutoAllocatedMemoryBytes(available, is32BitJava) / (1024L * 1024L));
        return Math.Max(mb, is32BitJava ? 256 : 512);
    }
}

public sealed record ResolvedJavaChoice(
    JavaInstallation Installation,
    string ExecutablePath,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Port of HMCL's <c>JavaVersionConstraint</c> layered over Choco's <see cref="JavaManager"/> and <see cref="JavaSelector"/>.
/// </summary>
public static class HmclJavaResolver
{
    public static async Task<ResolvedJavaChoice> ResolveAsync(
        ResolvedLaunchInstance instance,
        InstanceSettings settings,
        JavaManager javaManager,
        bool preferJavaw,
        CancellationToken cancellationToken = default)
    {
        var warnings = new List<string>();
        var preference = NormalizePreference(settings);

        // Ensure explicitly referenced Java paths are probed into JavaManager if present on disk.
        if (preference is JavaPreferenceExist exist && !string.IsNullOrWhiteSpace(exist.Path))
            await javaManager.AddOrGetAsync(exist.Path, cancellationToken: cancellationToken);
        else if (preference is JavaPreferenceRelative rel && !string.IsNullOrWhiteSpace(rel.RelativePath))
        {
            var resolvedRel = TryResolveRelativeJava(rel.RelativePath);
            if (resolvedRel is not null)
                await javaManager.AddOrGetAsync(resolvedRel, cancellationToken: cancellationToken);
        }
        if (!string.IsNullOrWhiteSpace(javaManager.SelectedPath))
            await javaManager.AddOrGetAsync(javaManager.SelectedPath, cancellationToken: cancellationToken);

        var enabled = javaManager.Entries
            .Where(e => e.IsEnabled && e.Installation.IsStillAvailable)
            .Select(e => e.Installation)
            .ToList();

        if (enabled.Count == 0)
        {
            await javaManager.ScanJavaAsync(cancellationToken: cancellationToken);
            enabled = javaManager.Entries
                .Where(e => e.IsEnabled && e.Installation.IsStillAvailable)
                .Select(e => e.Installation)
                .ToList();
        }

        if (enabled.Count == 0)
            throw new InvalidOperationException("未找到可用的 Java 运行时。请先在「设置 → Java」中扫描或手动添加 Java。");

        JavaInstallation? chosen = null;

        // 1. Explicit per-instance path (respect user's choice even if outside recommended range, emitting warning).
        if (preference is JavaPreferenceExist explicitExist)
        {
            chosen = FindByPath(javaManager.Entries, explicitExist.Path);
            if (chosen is null)
                throw new InvalidOperationException($"实例指定的 Java 不存在或不可用：{explicitExist.Path}");
            warnings.AddRange(EvaluateWarnings(instance, chosen));
            return BuildResult(chosen, preferJavaw, warnings);
        }

        // 2. Launcher-relative Java.
        if (preference is JavaPreferenceRelative explicitRel)
        {
            var relPath = TryResolveRelativeJava(explicitRel.RelativePath);
            chosen = relPath is null ? null : FindByPath(javaManager.Entries, relPath);
            if (chosen is null)
                throw new InvalidOperationException($"启动器目录下的 Java 不存在：{explicitRel.RelativePath}");
            warnings.AddRange(EvaluateWarnings(instance, chosen));
            return BuildResult(chosen, preferJavaw, warnings);
        }

        // 3. Explicit user version range (JavaPreferenceAuto with VersionRange, e.g. "[17,25)").
        Func<Version, bool>? customRange = null;
        if (preference is JavaPreferenceAuto autoPref && !string.IsNullOrWhiteSpace(autoPref.VersionRange))
        {
            if (HmclGameVersion.TryParseJavaVersionRange(autoPref.VersionRange, out var pred))
                customRange = pred;
            else
                warnings.Add($"实例 Java 版本范围「{autoPref.VersionRange}」无法解析，已回退为 HMCL 自动匹配。");
        }

        // 4. Global selected Java (when preference is global).
        if (preference is JavaPreferenceGlobal && !string.IsNullOrWhiteSpace(javaManager.SelectedPath))
        {
            var global = enabled.FirstOrDefault(j => PathsEqual(j.JavaExePath, javaManager.SelectedPath));
            if (global is not null && CheckMandatory(instance, global, out _) && (customRange is null || customRange(global.Version)))
            {
                warnings.AddRange(EvaluateWarnings(instance, global));
                return BuildResult(global, preferJavaw, warnings);
            }
        }

        // 5. HMCL constraint-based automatic selection:
        //    First prefer entries satisfying BOTH mandatory & recommended constraints;
        //    then fallback to mandatory-only.
        var pool = customRange is not null ? enabled.Where(j => customRange(j.Version)).ToList() : enabled;
        var mandatoryMatches = pool.Where(j => CheckMandatory(instance, j, out _)).ToList();

        if (mandatoryMatches.Count == 0 && javaManager.Entries.Count == enabled.Count)
        {
            await javaManager.ScanJavaAsync(cancellationToken: cancellationToken);
            enabled = javaManager.Entries
                .Where(e => e.IsEnabled && e.Installation.IsStillAvailable)
                .Select(e => e.Installation)
                .ToList();
            pool = customRange is not null ? enabled.Where(j => customRange(j.Version)).ToList() : enabled;
            mandatoryMatches = pool.Where(j => CheckMandatory(instance, j, out _)).ToList();
        }

        if (mandatoryMatches.Count > 0)
        {
            var preferredMajor = GetRecommendedMajor(instance);
            var ideal = mandatoryMatches.Where(j => EvaluateWarnings(instance, j).Count == 0).ToList();
            var candidates = ideal.Count > 0 ? ideal : mandatoryMatches;

            chosen = candidates
                .OrderByDescending(j => j.Is64Bit)
                .ThenBy(j => preferredMajor.HasValue && j.MajorVersion == preferredMajor.Value ? 0 : 1)
                .ThenBy(j => preferredMajor.HasValue ? Math.Abs(j.MajorVersion - preferredMajor.Value) : j.MajorVersion)
                .ThenBy(j => j.IsJre)
                .ThenByDescending(j => j.Version)
                .First();

            warnings.AddRange(EvaluateWarnings(instance, chosen));
            return BuildResult(chosen, preferJavaw, warnings);
        }

        var requirementSummary = DescribeRequirement(instance, preference is JavaPreferenceAuto a ? a.VersionRange : null);
        throw new InvalidOperationException($"没有兼容的 Java 运行时（需要 {requirementSummary}）。请在「设置 → Java」中扫描或添加对应版本的 Java。");
    }

    public static bool CheckMandatory(ResolvedLaunchInstance instance, JavaInstallation java, out string? reason)
    {
        reason = null;
        var gv = instance.DetectedGameVersion;
        var manifest = instance.LaunchManifest;
        var analyzer = instance.Analyzer;
        var major = java.MajorVersion;

        // Cleanroom (1.12.2) mandates Java 21 or 25.
        if (analyzer.Has(HmclComponentType.Cleanroom) && gv is not null && HmclGameVersion.Compare(gv, "1.12") >= 0 && HmclGameVersion.Compare(gv, "1.13") < 0)
        {
            var cleanroomVer = analyzer.GetVersion(HmclComponentType.Cleanroom);
            var minCleanroom = string.IsNullOrWhiteSpace(cleanroomVer) ? 21 : HmclGameJavaVersion.GetCleanroomJavaMajor(cleanroomVer);
            if (major < minCleanroom)
            {
                reason = $"Cleanroom 需要 Java {minCleanroom} 或更高版本";
                return false;
            }
            return true;
        }

        // LaunchWrapper < 1.13 on Minecraft <= 1.12.x requires Java <= 8 (URLClassLoader assumption).
        if (gv is not null && HmclGameVersion.Compare(gv, "1.13") < 0
            && string.Equals(manifest.MainClass, HmclGameComponentAnalyzer.LaunchWrapperMain, StringComparison.Ordinal)
            && manifest.EffectiveLibraries.Any(l => string.Equals(l.ArtifactId, "launchwrapper", StringComparison.Ordinal)
                && HmclVersionNumber.Compare(l.Version, "1.13") < 0))
        {
            if (major > 8)
            {
                reason = "Minecraft ≤ 1.12 的 LaunchWrapper 需要 Java 8";
                return false;
            }
        }

        // GAME_JSON constraint (for 1.7.10+ when javaVersion is declared in manifest).
        if (manifest.JavaVersion is { MajorVersion: > 0 } declared
            && (gv is null || HmclGameVersion.Compare(gv, "1.7.10") >= 0))
        {
            if (major < declared.MajorVersion)
            {
                reason = $"版本清单要求 Java {declared.MajorVersion} 或更高版本";
                return false;
            }
            return true;
        }

        // VANILLA fallback minimum table.
        var minVanilla = HmclGameJavaVersion.GetMinimumJavaMajor(gv);
        if (minVanilla.HasValue && major < minVanilla.Value)
        {
            reason = $"Minecraft {gv} 至少需要 Java {minVanilla.Value}";
            return false;
        }

        return true;
    }

    public static List<string> EvaluateWarnings(ResolvedLaunchInstance instance, JavaInstallation java)
    {
        var warnings = new List<string>();
        if (!CheckMandatory(instance, java, out var mandatoryReason) && mandatoryReason is not null)
            warnings.Add($"当前 Java {java.MajorVersion} 可能不兼容：{mandatoryReason}。");

        var gv = instance.DetectedGameVersion;
        var analyzer = instance.Analyzer;
        var major = java.MajorVersion;

        if (analyzer.Has(HmclComponentType.Forge) && gv is not null)
        {
            var suggested = GetForgeRecommendedMajor(gv);
            if (suggested.HasValue && major != suggested.Value)
                warnings.Add($"Minecraft {gv} + Forge 建议使用 Java {suggested.Value}（当前为 Java {major}）。");

            // MODLAUNCHER_8 JDK-8273826 warning (1.16.3 - 1.17.1)
            if (IsAffectedByModLauncher8(gv, analyzer.GetVersion(HmclComponentType.Forge)))
            {
                var safe = major switch
                {
                    > 17 => false,
                    8 => java.Version < new Version(1, 8, 0, 321),
                    11 => java.Version < new Version(11, 0, 14),
                    15 => java.Version < new Version(15, 0, 6),
                    17 => java.Version < new Version(17, 0, 2),
                    _ => true
                };
                if (!safe)
                    warnings.Add("检测到旧版 Forge ModLauncher 与当前较高小版本 Java 存在 JDK-8273826 兼容性问题，如崩溃请升级 Forge 或更换旧版 Java 8u312/17.0.1。");
            }
        }

        if (gv is not null && HmclGameVersion.Compare(gv, "1.13") >= 0 && major == 8 && java.Version < new Version(1, 8, 0, 51))
            warnings.Add("Minecraft 1.13+ 建议 Java 8u51 及以上版本。");

        return warnings;
    }

    public static int? GetRecommendedMajor(ResolvedLaunchInstance instance)
    {
        var gv = instance.DetectedGameVersion;
        if (instance.Analyzer.Has(HmclComponentType.Cleanroom))
        {
            var ver = instance.Analyzer.GetVersion(HmclComponentType.Cleanroom);
            return string.IsNullOrWhiteSpace(ver) ? 21 : HmclGameJavaVersion.GetCleanroomJavaMajor(ver);
        }
        if (instance.LaunchManifest.JavaVersion is { MajorVersion: > 0 } declared)
            return declared.MajorVersion;
        if (instance.Analyzer.Has(HmclComponentType.Forge) && gv is not null)
            return GetForgeRecommendedMajor(gv);
        return HmclGameJavaVersion.GetMinimumJavaMajor(gv) ?? (gv is not null && HmclGameVersion.Compare(gv, "1.13") < 0 ? 8 : null);
    }

    private static int? GetForgeRecommendedMajor(string gv)
    {
        if (HmclGameVersion.Compare(gv, "1.7.2") <= 0) return 7;
        if (HmclGameVersion.Compare(gv, "1.17") < 0) return 8;
        if (HmclGameVersion.Compare(gv, "1.18") < 0) return 16;
        if (HmclGameVersion.Compare(gv, "1.20.5") < 0) return 17;
        if (HmclGameVersion.Compare(gv, "26.1") < 0) return 21;
        return 25;
    }

    private static bool IsAffectedByModLauncher8(string gv, string? forgeVersion)
    {
        if (string.IsNullOrWhiteSpace(forgeVersion)) return false;
        return gv switch
        {
            "1.16.3" => HmclVersionNumber.Compare(forgeVersion, "34.1.27") >= 0,
            "1.16.4" => true,
            "1.16.5" => HmclVersionNumber.Compare(forgeVersion, "36.2.23") <= 0,
            "1.17.1" => HmclVersionNumber.IsBetween(forgeVersion, "37.0.60", "37.0.75"),
            _ => false
        };
    }

    private static string DescribeRequirement(ResolvedLaunchInstance instance, string? customRange)
    {
        if (!string.IsNullOrWhiteSpace(customRange)) return $"范围 {customRange}";
        if (instance.Analyzer.Has(HmclComponentType.Cleanroom))
        {
            var ver = instance.Analyzer.GetVersion(HmclComponentType.Cleanroom);
            return $"Java {(string.IsNullOrWhiteSpace(ver) ? 21 : HmclGameJavaVersion.GetCleanroomJavaMajor(ver))}+（Cleanroom）";
        }
        var rec = GetRecommendedMajor(instance);
        if (rec.HasValue) return $"Java {rec.Value}";
        return "兼容版本的 Java";
    }

    private static ResolvedJavaChoice BuildResult(JavaInstallation installation, bool preferJavaw, List<string> warnings)
    {
        var exe = preferJavaw && installation.JavawExePath is { } javaw && File.Exists(javaw)
            ? javaw
            : installation.JavaExePath;
        return new ResolvedJavaChoice(installation, exe, warnings);
    }

    private static JavaPreference NormalizePreference(InstanceSettings settings) =>
        settings.JavaPreference ?? settings.JavaMode switch
        {
            JavaMode.VersionRange => new JavaPreferenceAuto(settings.JavaVersionRange),
            JavaMode.InstanceBundled => new JavaPreferenceRelative(@"jre\bin\java.exe"),
            JavaMode.CustomPath when !string.IsNullOrWhiteSpace(settings.JavaPath) => new JavaPreferenceExist(settings.JavaPath),
            _ => new JavaPreferenceGlobal()
        };

    private static string? TryResolveRelativeJava(string relativePath)
    {
        try
        {
            var full = Path.GetFullPath(Path.Combine(LauncherPaths.LauncherRoot, relativePath));
            var root = LauncherPaths.LauncherRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static JavaInstallation? FindByPath(IReadOnlyList<JavaEntry> entries, string path)
    {
        var match = entries.FirstOrDefault(e => PathsEqual(e.Installation.JavaExePath, path) && e.Installation.IsStillAvailable);
        return match?.Installation;
    }

    private static bool PathsEqual(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }
}
