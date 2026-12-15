/*
 * Ported from Hello Minecraft! Launcher (HMCL / HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services.Launch;

internal static class HmclEmbeddedAssets
{
    public const string Log4j17 = "HMCL.log4j2-1.7.xml";
    public const string Log4j17Debug = "HMCL.log4j2-1.7-debug.xml";
    public const string Log4j112 = "HMCL.log4j2-1.12.xml";
    public const string Log4j112Debug = "HMCL.log4j2-1.12-debug.xml";
    public const string TransformerDiscoveryServiceJar = "HMCL.HMCLTransformerDiscoveryService-1.0.jar";

    public static byte[] ReadBytes(string logicalName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(logicalName)
            ?? throw new FileNotFoundException($"缺少内置 HMCL 启动资源：{logicalName}");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public static void ExtractOverwrite(string logicalName, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var bytes = ReadBytes(logicalName);
        var temp = destination + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { }
        }
    }

    public static void ExtractIfNeeded(string logicalName, string destination)
    {
        var bytes = ReadBytes(logicalName);
        if (File.Exists(destination))
        {
            try
            {
                if (new FileInfo(destination).Length == bytes.Length) return;
            }
            catch (IOException) { }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp = destination + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) try { File.Delete(temp); } catch (IOException) { }
        }
    }
}

public sealed record GeneratedLaunchCommand(
    HmclCommandBuilder Builder,
    IReadOnlyList<string> Arguments,
    string NativeDirectory,
    string JavaNativeDirectory,
    string AssetsDirectory,
    Encoding OutputEncoding,
    IReadOnlyDictionary<string, string> EnvironmentVariables,
    bool ShouldSetLegacyAppData);

/// <summary>
/// Port of HMCL's <c>DefaultLauncher</c> and <c>HMCLGameLauncher</c>.
/// Builds JVM and game command lines, extracts natives and Log4j2 configs, reconstructs virtual/legacy assets,
/// generates default <c>options.txt</c> language, exports <c>.bat</c>/<c>.ps1</c> launch scripts, and starts processes.
/// </summary>
public sealed class HmclDefaultLauncher
{
    public const int WindowsBatchCommandLineLimit = 32767;

    private readonly ResolvedLaunchInstance _instance;
    private readonly HmclAuthInfo _auth;
    private readonly HmclLaunchOptions _options;

    public HmclDefaultLauncher(ResolvedLaunchInstance instance, HmclAuthInfo auth, HmclLaunchOptions options)
    {
        _instance = instance;
        _auth = auth;
        _options = options;
    }

    public string GetNativeDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_options.CustomNativesDirectory))
            return Path.GetFullPath(_options.CustomNativesDirectory);

        var archName = _options.Java.Architecture switch
        {
            MachineArchitecture.X86 => "x86",
            MachineArchitecture.Arm64 => "arm64",
            _ => "x86_64"
        };
        return Path.GetFullPath(Path.Combine(_instance.InstanceDirectory, $"natives-windows-{archName}"));
    }

    public string GetLog4jConfigurationPath() =>
        Path.GetFullPath(Path.Combine(_instance.InstanceDirectory, "log4j2.xml"));

    public bool IsUsingLog4j() =>
        HmclGameVersion.Compare(_instance.DetectedGameVersion ?? "1.7", "1.7") >= 0;

    public GeneratedLaunchCommand GenerateCommandLine(bool reconstructAssets = true)
    {
        var manifest = _instance.LaunchManifest;
        var nativeFolder = GetNativeDirectory();
        var res = new HmclCommandBuilder();

        res.Add(_options.JavaExecutable);
        res.AddAllWithoutParsingAndReadExternal(_options.OverrideJavaArguments);

        if (_options.MaxMemoryMb is > 0)
            res.AddDefault("-Xmx", _options.MaxMemoryMb.Value + "m");

        if (_options.MinMemoryMb is > 0 && (_options.MaxMemoryMb is null || _options.MinMemoryMb <= _options.MaxMemoryMb))
            res.AddDefault("-Xms", _options.MinMemoryMb.Value + "m");

        var javaMajor = _options.Java.MajorVersion;
        if (_options.MetaspaceMb is > 0)
        {
            res.AddDefault(javaMajor < 8 ? "-XX:PermSize=" : "-XX:MetaspaceSize=", _options.MetaspaceMb.Value + "m");
        }

        res.AddAllDefaultWithoutParsing(_options.JavaArguments);

        var encoding = Encoding.UTF8;
        var encodingName = "UTF-8";
        var existingEncodingArg = res.AddDefault("-Dfile.encoding=", encodingName);
        if (existingEncodingArg is not null && !string.Equals(existingEncodingArg, "-Dfile.encoding=COMPAT", StringComparison.Ordinal))
        {
            var requested = existingEncodingArg["-Dfile.encoding=".Length..];
            encodingName = requested;
            encoding = TryResolveEncoding(requested);
        }

        if (javaMajor < 19)
        {
            res.AddDefault("-Dsun.stdout.encoding=", encodingName);
            res.AddDefault("-Dsun.stderr.encoding=", encodingName);
        }
        else
        {
            res.AddDefault("-Dstdout.encoding=", encodingName);
            res.AddDefault("-Dstderr.encoding=", encodingName);
        }

        // Fix Log4j2 RCE vulnerability (exact HMCL DefaultLauncher lines 139–146).
        res.AddDefault("-Djava.rmi.server.useCodebaseOnly=", "true");
        res.AddDefault("-Dcom.sun.jndi.rmi.object.trustURLCodebase=", "false");
        res.AddDefault("-Dcom.sun.jndi.cosnaming.object.trustURLCodebase=", "false");

        var formatMsgNoLookups = res.AddDefault("-Dlog4j2.formatMsgNoLookups=", "true");
        if (IsUsingLog4j() && (_options.EnableDebugLogOutput || !string.Equals(formatMsgNoLookups, "-Dlog4j2.formatMsgNoLookups=false", StringComparison.Ordinal)))
        {
            res.AddDefault("-Dlog4j.configurationFile=", GetLog4jConfigurationPath());
        }

        if (!_options.NoGeneratedJvmArgs)
        {
            res.AddDefault("-Dminecraft.client.jar=", Path.GetFullPath(_instance.PrimaryJarPath));

            var addProxyOptions = res.NoneMatch(arg =>
                arg.StartsWith("-Djava.net.useSystemProxies=", StringComparison.Ordinal)
                || arg.StartsWith("-Dhttp.proxy", StringComparison.Ordinal)
                || arg.StartsWith("-Dhttps.proxy", StringComparison.Ordinal)
                || arg.StartsWith("-DsocksProxy", StringComparison.Ordinal)
                || arg.StartsWith("-Djava.net.socks.", StringComparison.Ordinal));
            if (addProxyOptions)
                res.Add("-Djava.net.useSystemProxies=true");

            var is64Bit = _options.Java.Is64Bit;
            if (!_options.NoGeneratedOptimizingJvmArgs)
            {
                res.AddUnstableDefault("UnlockExperimentalVMOptions", true);
                res.AddUnstableDefault("UnlockDiagnosticVMOptions", true);

                var hasExplicitGc = !res.NoneMatch(arg =>
                    arg == "-XX:-UseG1GC" || (arg.StartsWith("-XX:+Use", StringComparison.Ordinal) && arg.EndsWith("GC", StringComparison.Ordinal)));

                if (!hasExplicitGc)
                {
                    if (_options.GcMode == GcMode.Zgc && javaMajor >= 15)
                    {
                        res.AddUnstableDefault("UseZGC", true);
                        if (javaMajor is 21 or 22)
                            res.AddUnstableDefault("ZGenerational", true);
                    }
                    else if (_options.GcMode != GcMode.Custom && javaMajor >= 8)
                    {
                        res.AddUnstableDefault("UseG1GC", true);
                        res.AddUnstableDefault("G1MixedGCCountTarget", "5");
                        res.AddUnstableDefault("G1NewSizePercent", "20");
                        res.AddUnstableDefault("G1ReservePercent", "20");
                        res.AddUnstableDefault("MaxGCPauseMillis", "50");
                        res.AddUnstableDefault("G1HeapRegionSize", "32m");
                    }
                }

                res.AddUnstableDefault("OmitStackTraceInFastThrow", false);

                if (javaMajor <= 8)
                    res.AddUnstableDefault("MaxInlineLevel", "15");

                var (totalMemory, _) = HmclSystemMemory.QueryPhysicalMemory();
                if (is64Bit && totalMemory > 4L * 1024 * 1024 * 1024)
                {
                    res.AddUnstableDefault("DontCompileHugeMethods", false);
                    res.AddUnstableDefault("MaxNodeLimit", "240000");
                    res.AddUnstableDefault("NodeLimitFudgeFactor", "8000");
                    res.AddUnstableDefault("TieredCompileTaskTimeout", "10000");
                    res.AddUnstableDefault("ReservedCodeCacheSize", "400M");
                    if (javaMajor >= 9)
                    {
                        res.AddUnstableDefault("NonNMethodCodeHeapSize", "12M");
                        res.AddUnstableDefault("ProfiledCodeHeapSize", "194M");
                    }
                    if (javaMajor >= 8)
                        res.AddUnstableDefault("NmethodSweepActivity", "1");
                }

                if (is64Bit && javaMajor is >= 25 and <= 26)
                    res.AddUnstableDefault("UseCompactObjectHeaders", true);

                if (!is64Bit)
                    res.AddDefault("-Xss", "1m");
            }

            if (javaMajor == 16)
                res.AddDefault("--illegal-access=", "permit");

            if (javaMajor is 24 or 25)
                res.AddDefault("--sun-misc-unsafe-memory-access=", "allow");

            res.AddDefault("-Dfml.ignoreInvalidMinecraftCertificates=", "true");
            res.AddDefault("-Dfml.ignorePatchDiscrepancies=", "true");
        }

        var libraryClasspath = BuildLibraryClasspath();
        if (_instance.Analyzer.Has(HmclComponentType.Cleanroom))
        {
            libraryClasspath.RemoveAll(c =>
                c.Contains("2.9.4-nightly-20150209", StringComparison.Ordinal)
                || c.Contains("platform-3.4.0", StringComparison.Ordinal)
                || c.Contains("icu4j-core-mojang", StringComparison.Ordinal));
        }

        var primaryJar = Path.GetFullPath(_instance.PrimaryJarPath);
        if (!File.Exists(primaryJar))
            throw new FileNotFoundException($"Minecraft 客户端 JAR 不存在：{primaryJar}");

        var classpath = new List<string>(libraryClasspath.Count + 1);
        var cpSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in libraryClasspath)
            if (cpSeen.Add(entry)) classpath.Add(entry);
        if (cpSeen.Add(primaryJar)) classpath.Add(primaryJar);

        var assetIndexId = manifest.GetEffectiveAssetIndex().Id;
        var gameAssets = reconstructAssets
            ? ReconstructAssets(assetIndexId)
            : Path.GetFullPath(Path.Combine(_instance.GameDirectory, "assets"));

        var config = BuildConfigurations(nativeFolder, gameAssets, classpath, assetIndexId);

        var javaNativeFolder = Path.GetFullPath(nativeFolder);
        var jvmArguments = manifest.Arguments?.Jvm;
        if (jvmArguments is not null)
        {
            jvmArguments = RewriteUnsafeBootstrapLauncherIgnoreList(jvmArguments, libraryClasspath);
            foreach (var jvmArg in jvmArguments)
            {
                if (jvmArg is HmclStringArgument strArg && strArg.Value.StartsWith("-Djava.library.path=", StringComparison.Ordinal))
                {
                    const string prefix = "-Djava.library.path=${natives_directory}/";
                    if (strArg.Value.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        try
                        {
                            var subDir = strArg.Value[prefix.Length..];
                            var candidate = Path.GetFullPath(Path.Combine(javaNativeFolder, subDir));
                            var rootWithSep = javaNativeFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                            if (candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                                javaNativeFolder = candidate;
                        }
                        catch (Exception exception) when (exception is ArgumentException or PathTooLongException or NotSupportedException) { }
                    }
                    break;
                }
            }
        }

        res.AddAll(HmclArguments.Expand(jvmArguments ?? HmclArguments.DefaultJvmArguments, config));

        foreach (var agent in _options.JavaAgents)
            if (!string.IsNullOrWhiteSpace(agent)) res.Add("-javaagent:" + agent);

        if (string.IsNullOrWhiteSpace(manifest.MainClass))
            throw new InvalidOperationException($"实例「{manifest.Id}」的版本清单缺少 mainClass。");
        res.Add(manifest.MainClass);

        if (manifest.MinecraftArguments is not null)
            res.AddAll(HmclArguments.ExpandStrings(HmclStringTokenizer.Tokenize(manifest.MinecraftArguments), config));

        var features = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["has_custom_resolution"] = _options.Width > 0 && _options.Height > 0
        };
        if (manifest.Arguments?.Game is not null)
            res.AddAll(HmclArguments.Expand(manifest.Arguments.Game, config, features));
        if (manifest.MinecraftArguments is not null)
            res.AddAll(HmclArguments.Expand(HmclArguments.DefaultGameArguments, config, features));

        AppendQuickPlayArguments(res, _instance.DetectedGameVersion);

        if (_options.Fullscreen)
            res.Add("--fullscreen");

        res.AddAllWithoutParsing(HmclArguments.ExpandStrings(_options.GameArguments, config));

        // Remove forbidden flags (HMCL DefaultLauncher line 433).
        if (javaMajor >= 9)
            res.RemoveAll(arg => arg == "-Xincgc");

        var rawList = res.ToList();
        if (rawList.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("生成的启动命令行包含空白参数，已中止启动。");

        var envVars = BuildEnvironmentVariables();
        var shouldSetLegacyAppData = ShouldOverrideLegacyAppData(manifest);

        return new GeneratedLaunchCommand(res, rawList, nativeFolder, javaNativeFolder, gameAssets, encoding, envVars, shouldSetLegacyAppData);
    }

    public void DecompressNatives(string destination)
    {
        var librariesDir = Path.Combine(_instance.GameDirectory, "libraries");
        var destRoot = Path.GetFullPath(destination);
        CleanDirectoryQuietly(destRoot);
        Directory.CreateDirectory(destRoot);
        var rootWithSep = destRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (var library in _instance.LaunchManifest.EffectiveLibraries)
        {
            if (!library.IsNative) continue;
            var jarPath = library.ResolveFilePath(librariesDir, _instance.InstanceDirectory);
            if (!File.Exists(jarPath))
                throw new FileNotFoundException($"找不到原生库 JAR：{jarPath}（{library.Name}）");

            using var archive = ZipFile.OpenRead(jarPath);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) || entry.FullName.EndsWith('/')) continue;
                var relative = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (!library.Extract.ShouldExtract(relative)) continue;

                var ext = Path.GetExtension(entry.Name).TrimStart('.').ToLowerInvariant();
                if (ext is "sha1" or "git") continue;

                var targetFile = Path.GetFullPath(Path.Combine(destRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
                if (!targetFile.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"原生库压缩包包含越界路径：{entry.FullName}");

                if (File.Exists(targetFile))
                {
                    try
                    {
                        if (new FileInfo(targetFile).Length == entry.Length) continue;
                    }
                    catch (IOException) { }
                    continue; // Matches HMCL setReplaceExistentFile(false)
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
                entry.ExtractToFile(targetFile, overwrite: false);
            }
        }
    }

    public void ExtractLog4jConfigurationFile()
    {
        var target = GetLog4jConfigurationPath();
        var isPre112 = _instance.DetectedGameVersion is not null
            && HmclGameVersion.Compare(_instance.DetectedGameVersion, "1.12") < 0;
        var resource = (isPre112, _options.EnableDebugLogOutput) switch
        {
            (true, true) => HmclEmbeddedAssets.Log4j17Debug,
            (true, false) => HmclEmbeddedAssets.Log4j17,
            (false, true) => HmclEmbeddedAssets.Log4j112Debug,
            (false, false) => HmclEmbeddedAssets.Log4j112
        };
        HmclEmbeddedAssets.ExtractOverwrite(resource, target);
    }

    /// <summary>
    /// Port of <c>DefaultGameInstance.reconstructAssets</c> for virtual and legacy <c>map_to_resources</c> indexes.
    /// </summary>
    public string ReconstructAssets(string assetId)
    {
        var assetsDir = Path.GetFullPath(Path.Combine(_instance.GameDirectory, "assets"));
        var indexFile = Path.Combine(assetsDir, "indexes", assetId + ".json");
        var virtualRoot = Path.Combine(assetsDir, "virtual", assetId);
        if (!File.Exists(indexFile)) return assetsDir;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(indexFile));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return assetsDir;

            var isVirtual = root.TryGetProperty("virtual", out var vEl) && vEl.ValueKind == JsonValueKind.True;
            var mapToResources = root.TryGetProperty("map_to_resources", out var mEl) && mEl.ValueKind == JsonValueKind.True;
            if (!isVirtual && !mapToResources) return assetsDir;

            if (!root.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object)
                return isVirtual ? virtualRoot : assetsDir;

            var resourcesDir = Path.GetFullPath(Path.Combine(_options.RunDirectory, "resources"));
            var virtualRootSep = Path.GetFullPath(virtualRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var resourcesRootSep = resourcesDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var existing = 0;
            var total = 0;

            foreach (var prop in objects.EnumerateObject())
            {
                total++;
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                if (!prop.Value.TryGetProperty("hash", out var hEl) || hEl.ValueKind != JsonValueKind.String) continue;
                var hash = hEl.GetString();
                if (string.IsNullOrWhiteSpace(hash) || hash.Length < 2) continue;

                var original = Path.Combine(assetsDir, "objects", hash[..2], hash);
                if (!File.Exists(original)) continue;
                existing++;

                var relPath = prop.Name.Replace('/', Path.DirectorySeparatorChar);
                if (isVirtual)
                {
                    var target = Path.GetFullPath(Path.Combine(virtualRoot, relPath));
                    if (target.StartsWith(virtualRootSep, StringComparison.OrdinalIgnoreCase) && !File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(original, target, overwrite: false);
                    }
                }
                if (mapToResources)
                {
                    var target = Path.GetFullPath(Path.Combine(resourcesDir, relPath));
                    if (target.StartsWith(resourcesRootSep, StringComparison.OrdinalIgnoreCase) && !File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(original, target, overwrite: false);
                    }
                }
            }

            if (isVirtual && existing * 10 >= total)
                return virtualRoot;
            return assetsDir;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return assetsDir;
        }
    }

    /// <summary>
    /// Port of <c>HMCLGameLauncher.generateOptionsTxt</c>: initializes default <c>lang:</c>
    /// with accurate Minecraft version casing (<c>zh_CN</c> for 1.1–1.10, <c>zh_cn</c> for 1.11+).
    /// </summary>
    public void GenerateOptionsTxtIfAbsent(CultureInfo? culture = null)
    {
        if (_options.DisableAutoGameOptions) return;
        var runDir = _options.RunDirectory;
        var optionsFile = Path.Combine(runDir, "options.txt");
        if (File.Exists(optionsFile)) return;

        var configDir = Path.Combine(runDir, "config");
        if (Directory.Exists(configDir))
        {
            try
            {
                if (HasOptionsTxtWithinDepth2(configDir)) return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }

        var gv = _instance.DetectedGameVersion;
        if (string.IsNullOrWhiteSpace(gv) || HmclGameVersion.Compare(gv, "1.1") < 0)
            return;

        var lang = ResolveLanguageTag(culture ?? CultureInfo.CurrentUICulture, gv);
        if (string.IsNullOrEmpty(lang)) return;

        if (HmclGameVersion.Compare(gv, "1.11") >= 0)
            lang = lang.ToLowerInvariant();

        try
        {
            Directory.CreateDirectory(runDir);
            File.WriteAllText(optionsFile, $"lang:{lang}\n", new UTF8Encoding(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    public static bool NeedsLwjglUnsafeAgent(HmclInstanceManifest manifest, int javaMajor) =>
        javaMajor is >= 25 and <= 26
        && manifest.EffectiveLibraries.Any(l =>
            l.Is("org.lwjgl", "lwjgl") && string.Equals(l.Version, "3.4.1", StringComparison.Ordinal) && l.Classifier is null);

    public void MakeLaunchScript(string scriptPath)
    {
        var ext = Path.GetExtension(scriptPath).TrimStart('.').ToLowerInvariant();
        var usePowerShell = ext == "ps1";
        if (!usePowerShell && ext != "bat")
            throw new ArgumentException("Windows 启动脚本扩展名必须为 .bat 或 .ps1。", nameof(scriptPath));

        GenerateOptionsTxtIfAbsent();
        var command = GenerateCommandLine(reconstructAssets: true);
        var batchCommand = usePowerShell ? null : command.Builder.ToBatchCommandLine();

        if (!usePowerShell && batchCommand!.Length > WindowsBatchCommandLineLimit)
            throw new InvalidOperationException($"命令行长度（{batchCommand.Length} 字符）超出 Windows .bat 限制（{WindowsBatchCommandLineLimit}），请改用 .ps1 启动脚本。");

        if (IsUsingLog4j()) ExtractLog4jConfigurationFile();
        if (!_options.UseCustomNatives) DecompressNatives(command.JavaNativeDirectory);

        Directory.CreateDirectory(_options.RunDirectory);
        var parent = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        using var writer = new StreamWriter(scriptPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: usePowerShell));
        if (usePowerShell)
        {
            if (command.ShouldSetLegacyAppData && Directory.GetParent(_options.GameDirectory) is { } appDataDir)
                writer.WriteLine($"$Env:APPDATA={HmclCommandBuilder.ToPowerShellString(appDataDir.FullName)}");
            foreach (var (key, value) in command.EnvironmentVariables)
                writer.WriteLine($"$Env:{key}={HmclCommandBuilder.ToPowerShellString(value)}");
            writer.WriteLine($"Set-Location -LiteralPath {HmclCommandBuilder.ToPowerShellString(Path.GetFullPath(_options.RunDirectory))}");
            writer.Write('&');
            foreach (var arg in command.Arguments)
            {
                writer.Write(' ');
                writer.Write(HmclCommandBuilder.ToPowerShellString(arg));
            }
            writer.WriteLine();
        }
        else
        {
            writer.WriteLine("@echo off");
            writer.WriteLine("chcp 65001 >nul");
            if (command.ShouldSetLegacyAppData && Directory.GetParent(_options.GameDirectory) is { } appDataDir)
                writer.WriteLine($"set APPDATA={appDataDir.FullName}");
            foreach (var (key, value) in command.EnvironmentVariables)
                writer.WriteLine($"set {key}={HmclCommandBuilder.ToBatchStringLiteral(value)}");
            writer.WriteLine();
            writer.WriteLine(new HmclCommandBuilder().AddAll("cd", "/D", Path.GetFullPath(_options.RunDirectory)).ToBatchCommandLine());
            writer.WriteLine(batchCommand);
            writer.WriteLine("pause");
        }
    }

    public Process StartProcess(GeneratedLaunchCommand command)
    {
        Directory.CreateDirectory(_options.RunDirectory);

        var startInfo = new ProcessStartInfo
        {
            FileName = command.Arguments[0],
            WorkingDirectory = Path.GetFullPath(_options.RunDirectory),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = command.OutputEncoding,
            StandardErrorEncoding = command.OutputEncoding,
            CreateNoWindow = true
        };

        for (var i = 1; i < command.Arguments.Count; i++)
            startInfo.ArgumentList.Add(command.Arguments[i]);

        if (command.ShouldSetLegacyAppData && Directory.GetParent(Path.GetFullPath(_options.GameDirectory)) is { } appDataDir)
            startInfo.Environment["APPDATA"] = appDataDir.FullName;

        foreach (var (key, value) in command.EnvironmentVariables)
            startInfo.Environment[key] = value;

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!process.Start())
            throw new IOException($"无法启动 Java 进程：{startInfo.FileName}");

        try
        {
            process.PriorityClass = _options.ProcessPriority switch
            {
                GameProcessPriority.High => ProcessPriorityClass.High,
                GameProcessPriority.AboveNormal => ProcessPriorityClass.AboveNormal,
                GameProcessPriority.BelowNormal => ProcessPriorityClass.BelowNormal,
                GameProcessPriority.Low => ProcessPriorityClass.Idle,
                _ => ProcessPriorityClass.Normal
            };
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }

        return process;
    }

    private List<string> BuildLibraryClasspath()
    {
        var librariesDir = Path.Combine(_instance.GameDirectory, "libraries");
        var analyzer = _instance.Analyzer;
        var processOptiFine = analyzer.Has(HmclComponentType.OptiFine)
            && (analyzer.Has(HmclComponentType.LiteLoader) || analyzer.Has(HmclComponentType.Forge));
        string? selectedOptiFineInstaller = null;

        var classpath = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var library in _instance.LaunchManifest.EffectiveLibraries)
        {
            if (!library.AppliesToCurrentEnvironment() || library.IsNative) continue;
            if (processOptiFine)
            {
                if (library.Is("optifine", "OptiFine"))
                {
                    var installer = new HmclLibrary(new HmclArtifact("optifine", "OptiFine", library.Version, "installer"));
                    var installerPath = installer.ResolveFilePath(librariesDir, _instance.InstanceDirectory);
                    if (File.Exists(installerPath))
                    {
                        selectedOptiFineInstaller = installerPath;
                        continue;
                    }
                }
                else if (library.Is("optifine", "launchwrapper-of"))
                {
                    continue;
                }
            }

            var path = library.ResolveFilePath(librariesDir, _instance.InstanceDirectory);
            if (File.Exists(path) && seen.Add(path))
                classpath.Add(path);
        }

        if (selectedOptiFineInstaller is not null
            && !string.Equals(_instance.LaunchManifest.MainClass, HmclGameComponentAnalyzer.ModLauncherMain, StringComparison.Ordinal)
            && seen.Add(selectedOptiFineInstaller))
        {
            classpath.Add(selectedOptiFineInstaller);
        }

        return classpath;
    }

    private IReadOnlyList<HmclArgument> RewriteUnsafeBootstrapLauncherIgnoreList(
        IReadOnlyList<HmclArgument> jvmArguments,
        IReadOnlyList<string> libraryClasspath)
    {
        if (!string.Equals(_instance.LaunchManifest.MainClass, HmclGameComponentAnalyzer.BootstrapLauncherMain, StringComparison.Ordinal))
            return jvmArguments;
        if (!_instance.Analyzer.Has(HmclComponentType.Forge) && !_instance.Analyzer.Has(HmclComponentType.NeoForge))
            return jvmArguments;
        var bootstrapVersion = _instance.Analyzer.BootstrapVersion;
        if (string.IsNullOrWhiteSpace(bootstrapVersion) || HmclVersionNumber.Compare(bootstrapVersion, "0.1.17") >= 0)
            return jvmArguments;

        var libDir = Path.GetFullPath(Path.Combine(_instance.GameDirectory, "libraries"));
        var libDirWithSep = libDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var rewritten = new List<HmclArgument>(jvmArguments.Count);
        var changed = false;

        foreach (var arg in jvmArguments)
        {
            if (arg is HmclStringArgument strArg && strArg.Value.StartsWith("-DignoreList=", StringComparison.Ordinal))
            {
                var ignoredSubstrings = strArg.Value["-DignoreList=".Length..].Split(',');
                var exactEntries = new List<string> { "${primary_jar}" };
                foreach (var cpItem in libraryClasspath)
                {
                    var full = Path.GetFullPath(cpItem);
                    var fileName = Path.GetFileName(full);
                    if (!ignoredSubstrings.Any(sub => sub.Length > 0 && fileName.Contains(sub, StringComparison.Ordinal)))
                        continue;

                    string entry;
                    if (full.StartsWith(libDirWithSep, StringComparison.OrdinalIgnoreCase))
                    {
                        var rel = Path.GetRelativePath(libDir, full).Replace(Path.DirectorySeparatorChar.ToString(), "${file_separator}", StringComparison.Ordinal);
                        entry = "${library_directory}${file_separator}" + rel;
                    }
                    else
                    {
                        entry = full;
                    }
                    var comma = entry.IndexOf(',');
                    exactEntries.Add(comma >= 0 ? entry[..comma] : entry);
                }

                rewritten.Add(new HmclStringArgument("-DignoreList=" + string.Join(",", exactEntries)));
                changed = true;
                continue;
            }
            rewritten.Add(arg);
        }

        return changed ? rewritten : jvmArguments;
    }

    private Dictionary<string, string> BuildConfigurations(
        string nativeFolder,
        string gameAssets,
        IReadOnlyList<string> classpath,
        string assetIndexId)
    {
        var manifest = _instance.LaunchManifest;
        var librariesDir = Path.GetFullPath(Path.Combine(_instance.GameDirectory, "libraries"));
        var primaryJar = Path.GetFullPath(_instance.PrimaryJarPath);
        var runDir = Path.GetFullPath(_options.RunDirectory);

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Official Minecraft launcher placeholders
            ["${auth_player_name}"] = _auth.Username,
            ["${auth_session}"] = _auth.AccessToken,
            ["${auth_access_token}"] = _auth.AccessToken,
            ["${auth_uuid}"] = _auth.CompactUuid,
            ["${version_name}"] = string.IsNullOrWhiteSpace(_options.VersionName) ? manifest.Id : _options.VersionName,
            ["${profile_name}"] = string.IsNullOrWhiteSpace(_options.ProfileName) ? "Minecraft" : _options.ProfileName,
            ["${version_type}"] = !string.IsNullOrWhiteSpace(_options.VersionType) ? _options.VersionType : manifest.ReleaseType ?? "unknown",
            ["${game_directory}"] = runDir,
            ["${user_type}"] = _auth.UserType,
            ["${assets_index_name}"] = assetIndexId,
            ["${user_properties}"] = _auth.UserProperties,
            ["${resolution_width}"] = _options.Width.ToString(CultureInfo.InvariantCulture),
            ["${resolution_height}"] = _options.Height.ToString(CultureInfo.InvariantCulture),
            ["${library_directory}"] = librariesDir,
            ["${classpath_separator}"] = Path.PathSeparator.ToString(),
            ["${primary_jar}"] = primaryJar,
            ["${language}"] = _options.LanguageTag ?? CultureInfo.CurrentUICulture.Name,
            ["${launcher_name}"] = _options.LauncherName,
            ["${launcher_version}"] = _options.LauncherVersion,
            ["${classpath}"] = string.Join(Path.PathSeparator, classpath),
            ["${game_assets}"] = gameAssets,
            ["${assets_root}"] = gameAssets,
            ["${natives_directory}"] = Path.GetFullPath(nativeFolder),

            // HMCL-defined compatibility placeholders
            ["${libraries_directory}"] = librariesDir,
            ["${file_separator}"] = Path.DirectorySeparatorChar.ToString(),
            ["${primary_jar_name}"] = Path.GetFileName(primaryJar)
        };
    }

    private void AppendQuickPlayArguments(HmclCommandBuilder res, string? gameVersion)
    {
        switch (_options.QuickPlay)
        {
            case QuickPlayTarget.MultiPlayer mp when HmclServerAddress.TryParse(mp.ServerAddress, out var parsed):
                if (HmclGameVersion.SupportsQuickPlay(gameVersion))
                {
                    res.Add("--quickPlayMultiplayer");
                    var hostPart = parsed.Host.Contains(':', StringComparison.Ordinal) ? $"[{parsed.Host}]" : parsed.Host;
                    res.Add(parsed.Port >= 0 ? mp.ServerAddress.Trim() : $"{hostPart}:25565");
                }
                else
                {
                    res.Add("--server");
                    res.Add(parsed.Host);
                    res.Add("--port");
                    res.Add(parsed.Port >= 0 ? parsed.Port.ToString(CultureInfo.InvariantCulture) : "25565");
                }
                break;
            case QuickPlayTarget.SinglePlayer sp when HmclGameVersion.SupportsQuickPlay(gameVersion):
                res.Add("--quickPlaySingleplayer");
                res.Add(sp.WorldFolderName);
                break;
            case QuickPlayTarget.Realm realm when HmclGameVersion.SupportsQuickPlay(gameVersion):
                res.Add("--quickPlayRealms");
                res.Add(realm.RealmId);
                break;
        }
    }

    private Dictionary<string, string> BuildEnvironmentVariables()
    {
        var versionName = string.IsNullOrWhiteSpace(_options.VersionName) ? _instance.LaunchManifest.Id : _options.VersionName;
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["INST_NAME"] = versionName,
            ["INST_ID"] = versionName,
            ["INST_DIR"] = Path.GetFullPath(_instance.InstanceDirectory),
            ["INST_MC_DIR"] = Path.GetFullPath(_options.RunDirectory),
            ["INST_JAVA"] = Path.GetFullPath(_options.Java.JavaExePath)
        };

        foreach (var loaderVar in _instance.Analyzer.GetModLoaderEnvVarNames())
            env[loaderVar] = "1";

        foreach (var (key, value) in _options.EnvironmentVariables)
            env[key] = value;

        return env;
    }

    private bool ShouldOverrideLegacyAppData(HmclInstanceManifest manifest)
    {
        var folderName = Path.GetFileName(Path.GetFullPath(_options.GameDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!string.Equals(folderName, ".minecraft", StringComparison.OrdinalIgnoreCase)) return false;
        if (_instance.DetectedGameVersion is not null && HmclGameVersion.Compare(_instance.DetectedGameVersion, "1.6") < 0)
            return true;
        var hasGameDirPlaceholder = (manifest.MinecraftArguments?.Contains("${game_directory}", StringComparison.Ordinal) == true)
            || (manifest.Arguments?.Game?.Any(a => a.ToString()?.Contains("${game_directory}", StringComparison.Ordinal) == true) == true);
        return !hasGameDirPlaceholder;
    }

    private static bool HasOptionsTxtWithinDepth2(string configDir)
    {
        foreach (var file in Directory.EnumerateFiles(configDir, "options.txt", SearchOption.TopDirectoryOnly))
            return true;
        foreach (var sub in Directory.EnumerateDirectories(configDir))
        {
            if (File.Exists(Path.Combine(sub, "options.txt"))) return true;
        }
        return false;
    }

    private static string ResolveLanguageTag(CultureInfo culture, string gameVersion)
    {
        var twoLetter = culture.TwoLetterISOLanguageName.ToLowerInvariant();
        var name = culture.Name;
        return twoLetter switch
        {
            "ar" => "ar_SA",
            "es" => "es_ES",
            "ja" => "ja_JP",
            "ru" => "ru_RU",
            "uk" => "uk_UA",
            "zh" => name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
                ? "zh_TW"
                : (name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || (name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase) && HmclGameVersion.Compare(gameVersion, "1.16") >= 0))
                    ? "zh_HK"
                    : "zh_CN",
            _ => string.Empty
        };
    }

    private static void CleanDirectoryQuietly(string dir)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { File.Delete(file); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private static Encoding TryResolveEncoding(string name)
    {
        try { return Encoding.GetEncoding(name); }
        catch (ArgumentException) { return Encoding.UTF8; }
    }

    internal static void TryApplyCustomWindowTitle(Process process, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var pid = (uint)process.Id;
                for (var attempt = 0; attempt < 60 && !process.HasExited; attempt++)
                {
                    var applied = false;
                    EnumWindows((hwnd, _) =>
                    {
                        if (!IsWindowVisible(hwnd)) return true;
                        GetWindowThreadProcessId(hwnd, out var ownerPid);
                        if (ownerPid == pid)
                        {
                            SetWindowTextW(hwnd, title);
                            applied = true;
                        }
                        return true;
                    }, IntPtr.Zero);
                    await Task.Delay(applied ? 2000 : 500);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowTextW(IntPtr hwnd, string text);
}
