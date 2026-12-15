/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.IO;
using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's <c>Log4jLevel</c>, <c>ExitWaiter</c> exit classification, and <c>CrashReportAnalyzer</c>.
/// </summary>
public static partial class HmclCrashAnalyzer
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(500);

    private static readonly string[] JvmFailureMarkers =
    [
        "Could not create the Java Virtual Machine.",
        "Error occurred during initialization of VM",
        "A fatal exception has occurred. Program will exit."
    ];

    private static readonly string[] AppCrashMarkers =
    [
        "Crash report saved to",
        "Could not save crash report to",
        "This crash report has been saved to:",
        "Unable to launch",
        "An exception was thrown, the game will display an error screen and halt."
    ];

    private sealed record AnalyzerRule(
        string Id,
        Regex Pattern,
        string Title,
        Func<Match, string> BuildSuggestion,
        Func<Match, string?>? BuildDetail = null);

    private static readonly AnalyzerRule[] Rules =
    [
        new("OPENJ9", Compile(@"(Open J9 is not supported|OpenJ9 is incompatible|\.J9VMInternals\.)"),
            "使用了不兼容的 OpenJ9 Java 虚拟机",
            _ => "Minecraft 及多数模组不支持 Eclipse OpenJ9，请在「设置 → Java」中改用 HotSpot（如 Temurin / Zulu / Oracle / Microsoft JDK）。"),
        new("TOO_OLD_JAVA", Compile(@"java\.lang\.UnsupportedClassVersionError: (.*?) version (?<expected>\d+)\.0"),
            "Java 版本过低",
            m =>
            {
                var major = int.TryParse(m.Groups["expected"].Value, out var cv) && cv >= 45 ? cv - 44 : 0;
                return major > 0
                    ? $"游戏或模组需要 Java {major} 及以上版本（class 文件版本 {m.Groups["expected"].Value}.0）。请在实例设置或全局设置中切换更高版本 Java。"
                    : "当前 Java 版本低于游戏或模组要求，请切换更高版本的 Java。";
            }),
        new("JAVA_VERSION_IS_TOO_HIGH", Compile(@"(Unable to make protected final java\.lang\.Class java\.lang\.ClassLoader\.defineClass|java\.lang\.NoSuchFieldException: ucp|Unsupported class file major version|because module java\.base does not export|java\.lang\.ClassNotFoundException: jdk\.nashorn\.api\.scripting\.NashornScriptEngineFactory|java\.lang\.ClassCastException: (java\.base/jdk|class jdk))"),
            "Java 版本过高",
            _ => "旧版 Minecraft 或加载器不兼容当前 Java 版本。1.12.2 及以下（非 Cleanroom）请使用 Java 8；1.18–1.20.4 请使用 Java 17。"),
        new("JVM_32BIT", Compile(@"(Could not reserve enough space for (.*?)KB object heap|The specified size exceeds the maximum representable size|Invalid maximum heap size)"),
            "内存分配超出当前 JVM 上限（可能为 32 位 Java）",
            _ => "请安装并切换到 64 位 Java，或适当调低实例的最大分配内存。"),
        new("OUT_OF_MEMORY", Compile(@"(java\.lang\.OutOfMemoryError|The system is out of physical RAM or swap space|Out of Memory Error|Too small maximum heap)"),
            "游戏内存不足（OutOfMemoryError）",
            _ => "请在实例设置中调高分配内存（MB），或关闭后台占用内存较多的程序。"),
        new("MEMORY_EXCEEDED", Compile(@"There is insufficient memory for the Java Runtime Environment to continue"),
            "系统可用物理内存不足",
            _ => "系统剩余内存不足以承载当前 -Xmx 设置，请降低分配内存或释放后台内存。"),
        new("GRAPHICS_DRIVER", Compile(@"(The driver does not appear to support OpenGL|Pixel format not accelerated|Couldn't set pixel format|org\.lwjgl\.LWJGLException|EXCEPTION_ACCESS_VIOLATION[\s\S]{0,600}# C  \[(ig|atio|nvoglv))"),
            "显卡驱动或 OpenGL 初始化失败",
            _ => "请更新显卡驱动，或在系统图形设置中为当前 Java 指定独立显卡运行。"),
        new("UNSATISFIED_LINK_ERROR", Compile(@"java\.lang\.UnsatisfiedLinkError: Failed to locate library: (?<name>[^\r\n]+)"),
            "缺少本地原生库（Natives）",
            m => $"未能加载原生库 {m.Groups["name"].Value.Trim()}。请关闭「关闭文件校验」后重新启动以补全原生库。"),
        new("INCOMPLETE_FORGE_INSTALLATION", Compile(@"(Cannot find launch target fmlclient, unable to launch|Could not find net/minecraft/client/Minecraft\.class in classloader SecureModuleClassLoader|Invalid paths argument, contained no existing paths: \[.*?(forge-.*?-client\.jar|fmlcore-.*?\.jar)\])"),
            "Forge / NeoForge 安装不完整",
            _ => "缺少 Forge / NeoForge 关键客户端文件或 processor 产物，请重新安装该加载器版本。"),
        new("MODLAUNCHER_8", Compile(@"java\.lang\.NoSuchMethodError: ('void sun\.security\.util\.ManifestEntryVerifier\.<init>\(java\.util\.jar\.Manifest\)'|sun\.security\.util\.ManifestEntryVerifier\.<init>\(Ljava/util/jar/Manifest;\)V)"),
            "旧版 Forge ModLauncher 与 Java 更新冲突（JDK-8273826）",
            _ => "请升级该版本的 Forge，或更换为 Java 8u312 / Java 17.0.1 等较低小版本。"),
        new("DUPLICATED_MOD", Compile(@"Found a duplicate mod (?<name>[^\r\n]+) at (?<path>[^\r\n]+)"),
            "检测到重复安装的 Mod",
            m => $"Mod「{m.Groups["name"].Value.Trim()}」重复安装，请移除 mods 目录中的多余副本。",
            m => m.Groups["path"].Value.Trim()),
        new("FORGE_FOUND_DUPLICATE_MODS", Compile(@"Found duplicate mods:(?<reason>[^\r\n]*(\r?\n\t[^\r\n]*)+)"),
            "Forge 检测到重复 Mod",
            _ => "请打开 mods 文件夹移除同 ID 的重复 Mod 文件。",
            m => m.Groups["reason"].Value.Trim()),
        new("FORGEMOD_RESOLUTION", Compile(@"Missing or unsupported mandatory dependencies:(?<reason>[^\r\n]*(\r?\n\t[^\r\n]*)+)"),
            "缺少必需的前置 Mod 或版本不匹配",
            _ => "请根据下方依赖提示安装缺失的前置 Mod，或调整版本。",
            m => m.Groups["reason"].Value.Trim()),
        new("MOD_RESOLUTION_MISSING", Compile(@"ModResolutionException: Could not find required mod: (?<src>[^\r\n]+) requires (?<dst>[^\r\n]+)"),
            "Fabric / Quilt 缺少前置 Mod",
            m => $"「{m.Groups["src"].Value.Trim()}」需要前置「{m.Groups["dst"].Value.Trim()}」。"),
        new("MOD_RESOLUTION_CONFLICT", Compile(@"ModResolutionException: Found conflicting mods: (?<src>[^\r\n]+) conflicts with (?<dst>[^\r\n]+)"),
            "Fabric / Quilt 存在 Mod 冲突",
            m => $"「{m.Groups["src"].Value.Trim()}」与「{m.Groups["dst"].Value.Trim()}」冲突，请禁用或移除其一。"),
        new("MOD_NAME", Compile(@"Invalid module name: '' is not a Java identifier"),
            "Mod 文件名不含拉丁字母或数字（JPMS 模块名非法）",
            _ => "Forge 会根据文件名生成 Java 模块名，请把纯中文/符号命名的 Mod 文件改名为包含英文字母或数字的名称。"),
        new("MIXIN_APPLY_MOD_FAILED", Compile(@"Mixin apply for mod (?<id>[^\s]+) failed"),
            "Mod Mixin 注入失败",
            m => $"Mod「{m.Groups["id"].Value.Trim()}」的 Mixin 注入失败，请检查其与游戏版本及其他 Mod 的兼容性。"),
        new("LOADING_CRASHED_FORGE", Compile(@"LoaderExceptionModCrash: Caught exception from (?<name>[^\r\n(]+?) \((?<id>[^)]+)\)"),
            "Forge Mod 加载时崩溃",
            m => $"Mod「{m.Groups["name"].Value.Trim()} ({m.Groups["id"].Value.Trim()})」在初始化阶段抛出异常。"),
        new("LOADING_CRASHED_FABRIC", Compile(@"Could not execute entrypoint stage '[^']*' due to errors, provided by '(?<id>[^']+)'!"),
            "Fabric Mod 入口初始化失败",
            m => $"Mod「{m.Groups["id"].Value.Trim()}」初始化失败，请检查其版本、配置或依赖。"),
        new("CONFIG", Compile(@"Failed loading config file (?<file>[^\s]+) of type [^\s]+ for modid (?<id>[^\r\n]+)"),
            "Mod 配置文件损坏",
            m => $"Mod「{m.Groups["id"].Value.Trim()}」的配置文件损坏，可尝试备份后删除 {m.Groups["file"].Value.Trim()} 并重新生成。"),
        new("OPTIFINE_REPEAT_INSTALLATION", Compile(@"ResolutionException: Module optifine reads another module named optifine"),
            "OptiFine 重复安装",
            _ => "版本已内置 OptiFine，同时 mods 目录中也存在 OptiFine JAR，请移除其中之一。"),
        new("NEOFORGE_FOREST_OPTIFINE", Compile(@"InvalidLauncherSetupException: Invalid Services found OptiFine"),
            "NeoForge 与 OptiFine 不兼容",
            _ => "请移除 OptiFine，改用 Sodium / Embeddium + Iris / Oculus 等现代优化模组。"),
        new("MOD_FILES_ARE_DECOMPRESSED", Compile(@"(The directories below appear to be extracted jar files|Extracted mod jars found, loading will NOT continue)"),
            "mods 目录中包含被解压的 Mod 文件夹",
            _ => "请勿手动解压 Mod JAR，删除解压出的文件夹并保留 .jar 文件。"),
        new("FILE_CHANGED", Compile(@"java\.lang\.SecurityException: SHA1 digest error for (?<file>[^\r\n]+)"),
            "游戏主 JAR 签名校验失败",
            m => $"文件 {m.Groups["file"].Value.Trim()} 已被修改或损坏，请重新校验/下载游戏文件。"),
        new("DEBUG_CRASH", Compile(@"Manually triggered debug crash"),
            "手动触发的调试崩溃（F3+C）",
            _ => "这是由玩家长按 F3+C 主动触发的测试崩溃，非启动器或游戏故障。"),
        new("RTSS_SODIUM", Compile(@"RivaTuner Statistics Server \(RTSS\) is not compatible with Sodium"),
            "RTSS 与 Sodium 不兼容",
            _ => "请更新 RTSS 或在启动游戏前暂时关闭 RivaTuner / 微星小飞机 OSD 叠加层。")
    ];

    private static readonly HashSet<string> PackageBlacklist = new(StringComparer.Ordinal)
    {
        "net", "minecraft", "item", "setup", "block", "assist", "optifine", "player", "unimi", "fastutil",
        "tileentity", "events", "common", "blockentity", "client", "entity", "mojang", "main", "gui", "world",
        "server", "dedicated", "map", "dsi", "renderer", "chunk", "model", "loading", "color", "pipeline",
        "inventory", "launcher", "physics", "particle", "gen", "registry", "worldgen", "texture", "biomes",
        "biome", "monster", "passive", "ai", "integrated", "tile", "state", "play", "override", "transformers",
        "structure", "nbt", "pathfinding", "audio", "entities", "items", "renderers", "storage", "universal",
        "oshi", "platform", "java", "lang", "util", "nio", "io", "sun", "reflect", "zip", "jar", "jdk",
        "nashorn", "scripts", "runtime", "internal", "mods", "mod", "impl", "org", "com", "cn", "cc", "jp",
        "core", "config", "registries", "lib", "ruby", "mc", "codec", "recipe", "channel", "embedded", "done",
        "netty", "network", "load", "github", "handler", "content", "feature", "file", "machine", "shader",
        "general", "helper", "init", "library", "api", "integration", "engine", "preload", "preinit",
        "hellominecraft", "jackhuang", "fml", "minecraftforge", "forge", "cpw", "modlauncher", "launchwrapper",
        "objectweb", "asm", "event", "eventhandler", "handshake", "modapi", "kcauldron", "fabricmc", "loader",
        "game", "knot", "launch", "mixin", "neoforged"
    };

    public static string StripAnsiEscapes(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('\u001B') < 0) return text;
        return AnsiEscapeRegex().Replace(text, string.Empty);
    }

    public static GameLogLevel? GuessLevel(string line)
    {
        GameLogLevel? level = null;
        var m = MinecraftLoggerRegex().Match(line);
        if (m.Success)
        {
            level = m.Groups["level"].Value switch
            {
                "INFO" => GameLogLevel.Info,
                "WARN" => GameLogLevel.Warn,
                "ERROR" => GameLogLevel.Error,
                "FATAL" => GameLogLevel.Fatal,
                "TRACE" => GameLogLevel.Trace,
                "DEBUG" => GameLogLevel.Debug,
                _ => null
            };
            var m2 = MinecraftLoggerCategoryRegex().Match(line);
            if (m2.Success)
            {
                var cat = m2.Groups["category"].Value;
                if (cat == "STDOUT") level = GameLogLevel.Info;
                else if (cat == "STDERR") level = GameLogLevel.Error;
            }
            if (line.Contains("STDERR]", StringComparison.Ordinal) || line.Contains("[STDERR/]", StringComparison.Ordinal))
                level = GameLogLevel.Error;
        }
        else
        {
            if (line.Contains("[INFO]", StringComparison.Ordinal) || line.Contains("[CONFIG]", StringComparison.Ordinal)
                || line.Contains("[FINE]", StringComparison.Ordinal) || line.Contains("[FINER]", StringComparison.Ordinal)
                || line.Contains("[FINEST]", StringComparison.Ordinal))
                level = GameLogLevel.Info;
            if (line.Contains("[SEVERE]", StringComparison.Ordinal) || line.Contains("[STDERR]", StringComparison.Ordinal))
                level = GameLogLevel.Error;
            if (line.Contains("[WARNING]", StringComparison.Ordinal))
                level = GameLogLevel.Warn;
            if (line.Contains("[DEBUG]", StringComparison.Ordinal))
                level = GameLogLevel.Debug;
        }

        if (line.Contains("overwriting existing", StringComparison.Ordinal))
            level = GameLogLevel.Fatal;
        return level;
    }

    public static GameExitType ClassifyExit(int exitCode, IReadOnlyList<GameLogEntry> logs, bool stopRequested)
    {
        if (stopRequested) return GameExitType.Interrupted;

        var errorLines = logs
            .Where(e => e.IsErrorStream || e.Level <= GameLogLevel.Error)
            .Select(e => e.Text)
            .ToList();

        if (exitCode != 0 && ContainsAny(errorLines, JvmFailureMarkers))
            return GameExitType.JvmError;

        if (exitCode != 0 || ContainsAny(logs.Select(e => e.Text), AppCrashMarkers))
            return GameExitType.ApplicationError;

        return GameExitType.Normal;
    }

    public static (string? CrashReportPath, IReadOnlyList<CrashDiagnosis> Diagnoses, IReadOnlyList<string> Keywords) Analyze(string combinedLog)
    {
        string? reportPath = null;
        string? reportText = null;
        var pathMatch = CrashReportLocationRegex().Match(combinedLog);
        if (pathMatch.Success)
        {
            var candidate = pathMatch.Groups["location"].Value.Trim();
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                reportPath = candidate;
                try
                {
                    if (File.Exists(candidate))
                    {
                        var info = new FileInfo(candidate);
                        if (info.Length <= 2 * 1024 * 1024)
                            reportText = File.ReadAllText(candidate);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            }
        }

        var corpus = string.IsNullOrEmpty(reportText) ? combinedLog : combinedLog + "\n" + reportText;
        var diagnoses = new List<CrashDiagnosis>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in Rules)
        {
            try
            {
                var match = rule.Pattern.Match(corpus);
                if (match.Success && seen.Add(rule.Id))
                    diagnoses.Add(new CrashDiagnosis(rule.Id, rule.Title, rule.BuildSuggestion(match), rule.BuildDetail?.Invoke(match)));
            }
            catch (RegexMatchTimeoutException) { }
        }

        var inlineReport = reportText ?? ExtractInlineCrashReport(combinedLog);
        var keywords = inlineReport is not null ? ExtractKeywords(inlineReport) : [];
        return (reportPath, diagnoses, keywords);
    }

    private static string? ExtractInlineCrashReport(string rawLog)
    {
        var begin = rawLog.LastIndexOf("---- Minecraft Crash Report ----", StringComparison.Ordinal);
        var end = rawLog.LastIndexOf("#@!@# Game crashed! Crash report saved to", StringComparison.Ordinal);
        if (begin < 0 || end <= begin) return null;
        return rawLog[begin..end];
    }

    private static IReadOnlyList<string> ExtractKeywords(string crashReport)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var st = CrashStackTraceRegex().Match(crashReport);
            if (!st.Success) return [];
            foreach (var line in st.Groups["stacktrace"].Value.Split('\n'))
            {
                var lm = StackTraceLineRegex().Match(line);
                if (!lm.Success) continue;
                var parts = lm.Groups["method"].Value.Split('.');
                for (var i = 0; i < parts.Length - 2; i++)
                {
                    var token = parts[i].Trim();
                    if (token.Length > 1 && !PackageBlacklist.Contains(token.ToLowerInvariant()))
                        result.Add(token);
                }
            }
        }
        catch (RegexMatchTimeoutException) { }
        return result.Take(12).ToArray();
    }

    private static bool ContainsAny(IEnumerable<string> lines, string[] markers)
    {
        foreach (var line in lines)
        {
            foreach (var marker in markers)
                if (line.Contains(marker, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static Regex Compile(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant, MatchTimeout);

    [GeneratedRegex(@"\u001B\[[0-9;]*[A-Za-z]")]
    private static partial Regex AnsiEscapeRegex();

    [GeneratedRegex(@"\[(?<timestamp>[0-9:]+)] \[[^/]+/(?<level>[^]]+)]")]
    private static partial Regex MinecraftLoggerRegex();

    [GeneratedRegex(@"\[(?<timestamp>[0-9:]+)] \[[^/]+/(?<level>[^]]+)] \[(?<category>[^]]+)]")]
    private static partial Regex MinecraftLoggerCategoryRegex();

    [GeneratedRegex(@"#@!@# Game crashed! Crash report saved to: #@!@# (?<location>[^\r\n]+)")]
    private static partial Regex CrashReportLocationRegex();

    [GeneratedRegex(@"Description: ([^\r\n]+)[\r\n]+(?<stacktrace>[\s\S]+?)A detailed walkthrough of the error", RegexOptions.None, 500)]
    private static partial Regex CrashStackTraceRegex();

    [GeneratedRegex(@"at (?<method>[^\s(]+)\((?<sourcefile>[^)]+)\)")]
    private static partial Regex StackTraceLineRegex();
}
