using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using ChocoMochaLauncher.Services.Java;
using ChocoMochaLauncher.Services.Launch;

namespace ChocoMochaLauncher.MetadataChecks;

internal static class HmclLaunchCoreChecks
{
    public static async Task RunAllAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        CheckOfflineUuidAndAccounts(Path.Combine(testRoot, "accounts"));
        CheckVersionNumberAndRanges();
        CheckCommandBuilderAndTokenizer(Path.Combine(testRoot, "cmd"));
        CheckServerAddress();
        CheckAutoMemoryFormula();
        CheckManifestResolutionAndNormalizer(Path.Combine(testRoot, "manifest"));
        CheckLauncherCommandNativesAssetsAndScripts(Path.Combine(testRoot, "launcher"));
        CheckCrashAnalyzerAndLogLevels();
        await CheckMicrosoftOAuthPipelineAsync(Path.Combine(testRoot, "ms-oauth"));
        await CheckCompletionServiceAsync(Path.Combine(testRoot, "completion"));
        await CheckRealJvmEndToEndLaunchAsync(Path.Combine(testRoot, "e2e"));
    }

    private static void CheckOfflineUuidAndAccounts(string dir)
    {
        // Known Java UUID.nameUUIDFromBytes("OfflinePlayer:Steve".getBytes(UTF_8)) == 536b00b7-... check exact MD5 v3:
        var steve = HmclAuthInfo.ComputeOfflineUuid("Steve");
        var expectedBytes = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:Steve"));
        expectedBytes[6] = (byte)((expectedBytes[6] & 0x0F) | 0x30);
        expectedBytes[8] = (byte)((expectedBytes[8] & 0x3F) | 0x80);
        var expectedHex = Convert.ToHexString(expectedBytes).ToLowerInvariant();
        Assert(steve.ToString("N") == expectedHex, $"Offline UUID mismatch: {steve:N} vs {expectedHex}");
        Assert(steve.ToString("D")[14] == '3', $"Offline UUID version nibble must be 3: {steve:D}");
        Assert(HmclAuthInfo.CreateOffline("Steve").UserType == HmclAuthInfo.UserTypeMsa, "Offline userType must match HMCL msa.");

        var settingsPath = Path.Combine(dir, "settings.json");
        var store = new SettingsStore(settingsPath);
        store.LoadAsync().GetAwaiter().GetResult();
        var accounts = new AccountManager(store);
        Assert(accounts.ActiveAccount is null, "Fresh account manager should have no active account.");

        var a1 = accounts.AddOfflineAccountAsync("Steve").GetAwaiter().GetResult();
        var a2 = accounts.AddOfflineAccountAsync("Alex", "00000000-0000-3000-8000-000000000042").GetAwaiter().GetResult();
        Assert(accounts.ActiveAccount?.Id == a2.Id, "Newly added account should become active.");
        Assert(a2.ParsedUuid == Guid.Parse("00000000-0000-3000-8000-000000000042"), "Custom UUID not preserved.");

        var reloaded = new SettingsStore(settingsPath);
        reloaded.LoadAsync().GetAwaiter().GetResult();
        var reloadedMgr = new AccountManager(reloaded);
        Assert(reloadedMgr.Accounts.Count == 2 && reloadedMgr.ActiveAccount?.Username == "Alex", "Accounts did not round-trip in settings.json.");
        reloadedMgr.RemoveAccountAsync(a2.Id).GetAwaiter().GetResult();
        Assert(reloadedMgr.ActiveAccount?.Id == a1.Id, "Removing active account did not fall back to remaining account.");
    }

    private static void CheckVersionNumberAndRanges()
    {
        Assert(HmclVersionNumber.Compare("0.1.16", "0.1.17") < 0, "0.1.16 < 0.1.17");
        Assert(HmclVersionNumber.Compare("1.20.5", "1.20.4") > 0, "1.20.5 > 1.20.4");
        Assert(HmclVersionNumber.Compare("1.0", "1") == 0, "1.0 == 1");
        Assert(HmclVersionNumber.Compare("1.0-beta", "1.0") < 0, "1.0-beta < 1.0");
        Assert(HmclGameVersion.Compare("26.1", "1.21.11") > 0, "26.1 > 1.21.11");
        Assert(HmclGameVersion.Compare("a1.0.5", "1.1") < 0, "a1.0.5 < 1.1");
        Assert(HmclGameVersion.SupportsQuickPlay("1.20"), "1.20 supports quickPlay");
        Assert(HmclGameVersion.SupportsQuickPlay("23w14a"), "23w14a supports quickPlay");
        Assert(!HmclGameVersion.SupportsQuickPlay("1.19.4"), "1.19.4 does not support quickPlay");
        Assert(!HmclGameVersion.SupportsQuickPlay("23w13a"), "23w13a does not support quickPlay");

        Assert(HmclGameVersion.TryParseJavaVersionRange("[17,25)", out var pred) && pred is not null, "Range [17,25) parse failed.");
        Assert(pred!(new Version(17, 0, 12)) && pred(new Version(21, 0, 7)) && !pred(new Version(25, 0, 0)) && !pred(new Version(16, 0, 2)),
            "Range [17,25) semantics failed.");
    }

    private static void CheckCommandBuilderAndTokenizer(string dir)
    {
        Directory.CreateDirectory(dir);
        var tokens = HmclStringTokenizer.Tokenize("-Dfoo=\"bar baz\" 'single quoted' $INST_NAME \"a`nb\"",
            new Dictionary<string, string> { ["INST_NAME"] = "MyPack" });
        Assert(tokens.SequenceEqual(["-Dfoo=bar baz", "single quoted", "MyPack", "a\nb"]),
            $"Unexpected tokens: {string.Join(" | ", tokens)}");

        var argFile = Path.Combine(dir, "jvm.args");
        File.WriteAllText(argFile, "# comment\n-Xmx6144m\n-XX:+UseZGC\n-Dfile.encoding=GB18030\n");
        var builder = new HmclCommandBuilder();
        builder.Add("java.exe");
        builder.AddAllWithoutParsingAndReadExternal(["@" + argFile]);
        Assert(builder.AddDefault("-Xmx", "4096m") == "-Xmx6144m", "@argfile -Xmx should suppress default -Xmx.");
        Assert(builder.AddUnstableDefault("UseZGC", false) == "-XX:+UseZGC", "@argfile -XX:+UseZGC should suppress default.");
        Assert(builder.AddDefault("-Dfile.encoding=", "UTF-8") == "-Dfile.encoding=GB18030", "@argfile encoding should be detected.");
        Assert(!builder.NoneMatch(a => a == "-XX:+UseZGC"), "NoneMatch should inspect @argfile options.");

        var redacted = HmclCommandBuilder.FormatRedacted(["java", "--accessToken", "secret-token-123"], "secret-token-123");
        Assert(!redacted.Contains("secret-token-123", StringComparison.Ordinal) && redacted.Contains("<access token>", StringComparison.Ordinal),
            "Access token was not redacted.");
    }

    private static void CheckServerAddress()
    {
        Assert(HmclServerAddress.TryParse("mc.example.com", out var a) && a.Host == "mc.example.com" && a.Port == -1, "Host-only parse failed.");
        Assert(HmclServerAddress.TryParse("mc.example.com:25566", out var b) && b.Host == "mc.example.com" && b.Port == 25566, "Host:port parse failed.");
        Assert(HmclServerAddress.TryParse("[::1]:25570", out var c) && c.Host == "::1" && c.Port == 25570, "IPv6 parse failed.");
        Assert(!HmclServerAddress.TryParse("bad:", out _), "Trailing colon should fail.");
        Assert(!HmclServerAddress.TryParse("bad:99999", out _), "Out-of-range port should fail.");
    }

    private static void CheckAutoMemoryFormula()
    {
        // 4.5 GiB available -> 4 GiB usable -> 3.2 GiB allocated (3276.8 MiB)
        var mem4 = HmclSystemMemory.GetAutoAllocatedMemoryBytes((long)(4.5 * 1024 * 1024 * 1024), is32BitJava: false);
        Assert(mem4 / (1024 * 1024) == 3276, $"Unexpected 4.5 GiB auto memory: {mem4 / (1024 * 1024)} MiB");
        // 32-bit capped at 768 MiB
        var mem32 = HmclSystemMemory.GetAutoAllocatedMemoryBytes(8L * 1024 * 1024 * 1024, is32BitJava: true);
        Assert(mem32 == 768L * 1024 * 1024, "32-bit auto memory must cap at 768 MiB.");
        // Very large RAM capped at 16 GiB
        var memHuge = HmclSystemMemory.GetAutoAllocatedMemoryBytes(128L * 1024 * 1024 * 1024, is32BitJava: false);
        Assert(memHuge == 16L * 1024 * 1024 * 1024, "64-bit auto memory must cap at 16 GiB.");
    }

    private static void CheckManifestResolutionAndNormalizer(string dir)
    {
        var versions = Path.Combine(dir, "versions");
        Directory.CreateDirectory(Path.Combine(versions, "1.20.1"));
        Directory.CreateDirectory(Path.Combine(versions, "child-forge"));
        File.WriteAllBytes(Path.Combine(versions, "1.20.1", "1.20.1.jar"), CreateZipBytes(("version.json", "{\"id\":\"1.20.1\"}")));

        File.WriteAllText(Path.Combine(versions, "1.20.1", "1.20.1.json"), """
        {
          "id": "1.20.1",
          "type": "release",
          "mainClass": "net.minecraft.client.main.Main",
          "javaVersion": { "majorVersion": 17 },
          "assetIndex": { "id": "5", "url": "https://example.invalid/5.json" },
          "arguments": {
            "jvm": ["-Djava.library.path=${natives_directory}", "-cp", "${classpath}"],
            "game": ["--username", "${auth_player_name}", "--version", "${version_name}"]
          },
          "libraries": [
            { "name": "org.glavo:log4j-patch:1.0" },
            { "name": "com.google.guava:guava:31.1-jre" },
            { "name": "org.lwjgl:lwjgl:3.3.1" },
            { "name": "org.lwjgl:lwjgl:3.3.1:natives-windows" }
          ]
        }
        """);

        File.WriteAllText(Path.Combine(versions, "child-forge", "child-forge.json"), """
        {
          "id": "child-forge",
          "inheritsFrom": "1.20.1",
          "mainClass": "cpw.mods.bootstraplauncher.BootstrapLauncher",
          "arguments": {
            "jvm": ["-DignoreList=bootstraplauncher,client-extra"],
            "game": ["--fml.forgeVersion", "47.2.0"]
          },
          "libraries": [
            { "name": "com.google.guava:guava:32.1-jre" },
            { "name": "net.minecraftforge:fmlloader:1.20.1-47.2.0" },
            { "name": "cpw.mods:bootstraplauncher:1.1.2" }
          ]
        }
        """);

        var resolved = HmclManifestLoader.LoadAndResolve(dir, "child-forge");
        Assert(resolved.DetectedGameVersion == "1.20.1", $"Expected 1.20.1, got {resolved.DetectedGameVersion}");
        Assert(resolved.Analyzer.Has(HmclComponentType.Forge), "Forge component should be detected.");
        Assert(resolved.LaunchManifest.EffectiveLibraries.All(l => !l.Is("org.glavo", "log4j-patch")), "Obsolete log4j-patch must be removed.");
        Assert(resolved.LaunchManifest.EffectiveLibraries.Count(l => l.Is("com.google.guava", "guava")) == 1
            && resolved.LaunchManifest.EffectiveLibraries.Single(l => l.Is("com.google.guava", "guava")).Version == "32.1-jre",
            "UniqueLibraries should keep newer Guava 32.1-jre.");
        Assert(resolved.LaunchManifest.EffectiveLibraries.Count(l => l.Is("org.lwjgl", "lwjgl")) == 2,
            "Distinct classifier (jar + natives-windows) must both be retained.");
        Assert(resolved.LaunchManifest.Arguments!.Jvm!.OfType<HmclStringArgument>()
            .Any(a => a.Value.StartsWith("-DignoreList=", StringComparison.Ordinal) && a.Value.Contains("${primary_jar_name}", StringComparison.Ordinal)),
            "BootstrapLauncher >= 0.1.17 must append ${primary_jar_name} to -DignoreList=.");

        // HMCL patches priority sorting + LegacyFabric duplicate ASM removal
        var patched = HmclManifestLoader.ParseManifestJson("""
        {
          "id": "lf-1.8.9",
          "root": true,
          "patches": [
            { "id": "legacyfabric", "version": "0.15.0", "priority": 30000, "mainClass": "net.fabricmc.loader.impl.launch.knot.KnotClient",
              "libraries": [
                { "name": "net.fabricmc:fabric-loader:0.15.0" },
                { "name": "net.legacyfabric:intermediary:1.8.9" },
                { "name": "org.ow2.asm:asm:9.6" }
              ]
            },
            { "id": "game", "version": "1.8.9", "priority": 0, "mainClass": "net.minecraft.client.main.Main",
              "libraries": [{ "name": "org.ow2.asm:asm-all:5.0.3" }]
            }
          ]
        }
        """);
        Directory.CreateDirectory(Path.Combine(versions, "lf-1.8.9"));
        File.WriteAllText(Path.Combine(versions, "lf-1.8.9", "lf-1.8.9.json"), """
        {
          "id": "lf-1.8.9",
          "root": true,
          "patches": [
            { "id": "legacyfabric", "version": "0.15.0", "priority": 30000, "mainClass": "net.fabricmc.loader.impl.launch.knot.KnotClient",
              "libraries": [
                { "name": "net.fabricmc:fabric-loader:0.15.0" },
                { "name": "net.legacyfabric:intermediary:1.8.9" },
                { "name": "org.ow2.asm:asm:9.6" }
              ]
            },
            { "id": "game", "version": "1.8.9", "priority": 0, "mainClass": "net.minecraft.client.main.Main",
              "libraries": [{ "name": "org.ow2.asm:asm-all:5.0.3" }]
            }
          ]
        }
        """);
        _ = patched;
        var lfResolved = HmclManifestLoader.LoadAndResolve(dir, "lf-1.8.9");
        Assert(lfResolved.LaunchManifest.MainClass == "net.fabricmc.loader.impl.launch.knot.KnotClient", "Patch priority merge failed.");
        Assert(lfResolved.LaunchManifest.EffectiveLibraries.All(l => !l.Is("org.ow2.asm", "asm-all")), "LegacyFabric duplicate asm-all should be removed.");

        // ModLauncher + OptiFine -> injects transformer-discovery-service
        var mlManifest = HmclManifestLoader.ParseManifestJson("""
        {
          "id": "ml-of",
          "mainClass": "cpw.mods.modlauncher.Launcher",
          "libraries": [
            { "name": "net.minecraftforge:forge:1.16.5-36.2.39" },
            { "name": "optifine:OptiFine:1.16.5_HD_U_G8" }
          ]
        }
        """);
        var mlRepaired = HmclManifestNormalizer.RepairForLaunch(mlManifest);
        Assert(mlRepaired.EffectiveLibraries.Any(l => l.Is("org.jackhuang.hmcl", "transformer-discovery-service")),
            "ModLauncher + OptiFine must add org.jackhuang.hmcl:transformer-discovery-service.");
        Assert(mlRepaired.Arguments!.Jvm!.OfType<HmclStringArgument>().Any(a => a.Value.StartsWith("-Dhmcl.transformer.candidates=", StringComparison.Ordinal)),
            "ModLauncher + OptiFine must inject -Dhmcl.transformer.candidates=.");

        // LaunchWrapper tweaker repair (Forge + LiteLoader + OptiFine)
        var lwManifest = HmclManifestLoader.ParseManifestJson("""
        {
          "id": "lw-1.12.2",
          "mainClass": "net.minecraft.launchwrapper.Launch",
          "minecraftArguments": "--username ${auth_player_name} --tweakClass optifine.OptiFineTweaker --tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker",
          "libraries": [
            { "name": "net.minecraftforge:forge:1.12.2-14.23.5.2859" },
            { "name": "com.mumfrey:liteloader:1.12.2" },
            { "name": "optifine:OptiFine:1.12.2_HD_U_G5" }
          ]
        }
        """);
        var lwRepaired = HmclManifestNormalizer.RepairForLaunch(lwManifest);
        Assert(lwRepaired.MinecraftArguments!.Contains("optifine.OptiFineForgeTweaker", StringComparison.Ordinal)
            && lwRepaired.MinecraftArguments.Contains(HmclGameComponentAnalyzer.LiteLoaderTweaker, StringComparison.Ordinal),
            $"LaunchWrapper tweaker repair failed: {lwRepaired.MinecraftArguments}");
    }

    private static void CheckLauncherCommandNativesAssetsAndScripts(string dir)
    {
        // Include "asm" in game path to verify old BootstrapLauncher < 0.1.17 substring ignoreList rewrite!
        var gameDir = Path.Combine(dir, "asm-path-game");
        var verDir = Path.Combine(gameDir, "versions", "1.17.1-forge");
        var libDir = Path.Combine(gameDir, "libraries");
        Directory.CreateDirectory(verDir);

        var primaryJar = Path.Combine(verDir, "1.17.1-forge.jar");
        File.WriteAllBytes(primaryJar, CreateZipBytes(("version.json", "{\"id\":\"1.17.1\"}")));

        var asmJar = Path.Combine(libDir, "org", "ow2", "asm", "asm", "9.1", "asm-9.1.jar");
        var extraJar = Path.Combine(libDir, "com", "example", "demo", "1.0", "demo-1.0.jar");
        var nativeJar = Path.Combine(libDir, "org", "lwjgl", "lwjgl", "3.2.2", "lwjgl-3.2.2-natives-windows.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(asmJar)!);
        Directory.CreateDirectory(Path.GetDirectoryName(extraJar)!);
        Directory.CreateDirectory(Path.GetDirectoryName(nativeJar)!);
        File.WriteAllBytes(asmJar, CreateZipBytes(("a.txt", "asm")));
        File.WriteAllBytes(extraJar, CreateZipBytes(("b.txt", "demo")));
        File.WriteAllBytes(nativeJar, CreateZipBytes(
            ("lwjgl.dll", "binary-dll"),
            ("lwjgl.dll.sha1", "skip-me"),
            ("META-INF/MANIFEST.MF", "skip-meta")));

        // Virtual + map_to_resources asset index fixture
        var objContent = Encoding.UTF8.GetBytes("sound-data");
        var objHash = Convert.ToHexString(SHA1.HashData(objContent)).ToLowerInvariant();
        var objPath = Path.Combine(gameDir, "assets", "objects", objHash[..2], objHash);
        Directory.CreateDirectory(Path.GetDirectoryName(objPath)!);
        File.WriteAllBytes(objPath, objContent);
        var idxPath = Path.Combine(gameDir, "assets", "indexes", "legacy-test.json");
        Directory.CreateDirectory(Path.GetDirectoryName(idxPath)!);
        File.WriteAllText(idxPath, "{\"virtual\":true,\"map_to_resources\":true,\"objects\":{\"sounds/click.ogg\":{\"hash\":\"" + objHash + "\",\"size\":" + objContent.Length + "}}}");

        File.WriteAllText(Path.Combine(verDir, "1.17.1-forge.json"), """
        {
          "id": "1.17.1-forge",
          "mainClass": "cpw.mods.bootstraplauncher.BootstrapLauncher",
          "assetIndex": { "id": "legacy-test" },
          "arguments": {
            "jvm": [
              "-DignoreList=asm,client-extra",
              "-Djava.library.path=${natives_directory}/sub",
              "-cp",
              "${classpath}"
            ],
            "game": [
              "--username", "${auth_player_name}",
              "--uuid", "${auth_uuid}",
              "--accessToken", "${auth_access_token}",
              "--gameDir", "${game_directory}",
              "--assetsDir", "${assets_root}"
            ]
          },
          "libraries": [
            { "name": "net.minecraftforge:fmlloader:1.17.1-37.0.1" },
            { "name": "cpw.mods:bootstraplauncher:0.1.16" },
            { "name": "org.ow2.asm:asm:9.1" },
            { "name": "com.example:demo:1.0" },
            {
              "name": "org.lwjgl:lwjgl:3.2.2",
              "natives": { "windows": "natives-windows" },
              "extract": { "exclude": ["META-INF/"] }
            }
          ]
        }
        """);

        var resolved = HmclManifestLoader.LoadAndResolve(gameDir, "1.17.1-forge");
        var fakeJava = new JavaInstallation(dir, new Version(16, 0, 2), JavaBrand.EclipseTemurin, MachineArchitecture.X64, true, false);
        var auth = HmclAuthInfo.CreateOffline("ChocoTester");
        var options = new HmclLaunchOptions
        {
            InstanceId = "1.17.1-forge",
            GameDirectory = gameDir,
            InstanceDirectory = verDir,
            RunDirectory = verDir,
            Java = fakeJava,
            JavaExecutable = Path.Combine(dir, "java.exe"),
            MaxMemoryMb = 2048,
            Fullscreen = true,
            OverrideJavaArguments = ["-Xincgc"],
            QuickPlay = new QuickPlayTarget.MultiPlayer("play.example.com")
        };

        var launcher = new HmclDefaultLauncher(resolved, auth, options);
        var cmd = launcher.GenerateCommandLine(reconstructAssets: true);

        Assert(cmd.Arguments.Contains("--illegal-access=permit"), "Java 16 must add --illegal-access=permit.");
        Assert(!cmd.Arguments.Contains("-Xincgc"), "-Xincgc must be stripped on Java >= 9.");
        Assert(cmd.Arguments.Contains("-Dsun.stdout.encoding=UTF-8"), "Java < 19 should use sun.stdout.encoding.");
        Assert(cmd.Arguments.Contains("-Dlog4j2.formatMsgNoLookups=true"), "Log4j2 mitigation flag missing.");
        Assert(cmd.Arguments.Contains("--fullscreen"), "--fullscreen missing.");
        Assert(cmd.Arguments.Contains("--server") && cmd.Arguments.Contains("play.example.com") && cmd.Arguments.Contains("25565"),
            "MC 1.17.1 should use --server / --port instead of --quickPlayMultiplayer.");
        Assert(cmd.JavaNativeDirectory.EndsWith(Path.Combine("natives-windows-x86_64", "sub"), StringComparison.OrdinalIgnoreCase),
            $"Expected subdir native directory, got {cmd.JavaNativeDirectory}");
        Assert(cmd.EnvironmentVariables["INST_FORGE"] == "1", "INST_FORGE env var missing.");

        var ignoreArg = cmd.Arguments.Single(a => a.StartsWith("-DignoreList=", StringComparison.Ordinal));
        Assert(ignoreArg.Contains(primaryJar, StringComparison.OrdinalIgnoreCase)
            && ignoreArg.Contains(asmJar, StringComparison.OrdinalIgnoreCase)
            && !ignoreArg.Contains(extraJar, StringComparison.OrdinalIgnoreCase),
            $"BootstrapLauncher < 0.1.17 ignoreList rewrite failed: {ignoreArg}");

        // Virtual & map_to_resources reconstruction
        Assert(File.Exists(Path.Combine(gameDir, "assets", "virtual", "legacy-test", "sounds", "click.ogg")), "Virtual asset not reconstructed.");
        Assert(File.Exists(Path.Combine(verDir, "resources", "sounds", "click.ogg")), "Legacy resources/ asset not copied.");

        // Natives decompression filters
        launcher.DecompressNatives(cmd.JavaNativeDirectory);
        Assert(File.Exists(Path.Combine(cmd.JavaNativeDirectory, "lwjgl.dll")), "lwjgl.dll should be extracted.");
        Assert(!File.Exists(Path.Combine(cmd.JavaNativeDirectory, "lwjgl.dll.sha1")), ".sha1 should be skipped.");
        Assert(!File.Exists(Path.Combine(cmd.JavaNativeDirectory, "META-INF", "MANIFEST.MF")), "META-INF/ should be excluded.");

        // Log4j2 extraction + options.txt casing
        launcher.ExtractLog4jConfigurationFile();
        var log4jText = File.ReadAllText(launcher.GetLog4jConfigurationPath());
        Assert(log4jText.Contains("%msg{nolookups}", StringComparison.Ordinal), "1.12+ log4j2.xml should contain nolookups.");

        launcher.GenerateOptionsTxtIfAbsent(CultureInfo.GetCultureInfo("zh-CN"));
        Assert(File.ReadAllText(Path.Combine(verDir, "options.txt")).Trim() == "lang:zh_cn", "1.17.1 options.txt should be lowercase zh_cn.");

        // Launch script exports (.ps1 UTF-8 BOM + .bat)
        var ps1 = Path.Combine(dir, "launch.ps1");
        var bat = Path.Combine(dir, "launch.bat");
        launcher.MakeLaunchScript(ps1);
        launcher.MakeLaunchScript(bat);
        var ps1Bytes = File.ReadAllBytes(ps1);
        Assert(ps1Bytes.Length > 3 && ps1Bytes[0] == 0xEF && ps1Bytes[1] == 0xBB && ps1Bytes[2] == 0xBF, "PS1 script should include UTF-8 BOM.");
        Assert(File.ReadAllText(bat).Contains("@echo off", StringComparison.Ordinal), "BAT script should begin with @echo off.");

        // Check Java 25 flags + ZGC on Java 21
        var java25 = new JavaInstallation(dir, new Version(25, 0, 2), JavaBrand.Zulu, MachineArchitecture.X64, true, false);
        var cmd25 = new HmclDefaultLauncher(resolved, auth, new HmclLaunchOptions
        {
            InstanceId = "1.17.1-forge",
            GameDirectory = gameDir,
            InstanceDirectory = verDir,
            RunDirectory = verDir,
            Java = java25,
            JavaExecutable = Path.Combine(dir, "java.exe"),
            GcMode = GcMode.Zgc
        }).GenerateCommandLine(reconstructAssets: false);
        Assert(cmd25.Arguments.Contains("-Dstdout.encoding=UTF-8"), "Java 19+ should use stdout.encoding.");
        Assert(cmd25.Arguments.Contains("--sun-misc-unsafe-memory-access=allow"), "Java 25 must add unsafe memory access allow.");
        Assert(cmd25.Arguments.Contains("-XX:+UseCompactObjectHeaders"), "Java 25 x64 must add UseCompactObjectHeaders.");
        Assert(cmd25.Arguments.Contains("-XX:+UseZGC") && !cmd25.Arguments.Contains("-XX:+ZGenerational"),
            "Java 25 ZGC should not emit removed -XX:+ZGenerational.");
    }

    private static void CheckCrashAnalyzerAndLogLevels()
    {
        Assert(HmclCrashAnalyzer.GuessLevel("[12:00:00] [Render thread/WARN]: hello") == GameLogLevel.Warn, "WARN level parse failed.");
        Assert(HmclCrashAnalyzer.GuessLevel("[12:00:00] [main/INFO] [STDERR]: err") == GameLogLevel.Error, "STDERR category override failed.");
        Assert(HmclCrashAnalyzer.StripAnsiEscapes("\u001B[31mRed\u001B[0m") == "Red", "ANSI escape strip failed.");

        var (_, diagnoses, _) = HmclCrashAnalyzer.Analyze(
            "java.lang.OutOfMemoryError: Java heap space\njava.lang.UnsupportedClassVersionError: Foo has been compiled by a more recent version (class file version 65.0)");
        Assert(diagnoses.Any(d => d.RuleId == "OUT_OF_MEMORY"), "OOM crash rule missed.");
        Assert(diagnoses.Any(d => d.RuleId == "TOO_OLD_JAVA" && d.Suggestion.Contains("Java 21", StringComparison.Ordinal)),
            "TOO_OLD_JAVA rule did not map class version 65 -> Java 21.");

        var jvmExit = HmclCrashAnalyzer.ClassifyExit(1,
            [new GameLogEntry(DateTimeOffset.Now, "Could not create the Java Virtual Machine.", GameLogLevel.Error, true)],
            stopRequested: false);
        Assert(jvmExit == GameExitType.JvmError, "JVM exit classification failed.");
    }

    private static async Task CheckCompletionServiceAsync(string dir)
    {
        var gameDir = Path.Combine(dir, "game");
        var verDir = Path.Combine(gameDir, "versions", "1.20.1-test");
        Directory.CreateDirectory(verDir);

        var clientBytes = CreateZipBytes(("version.json", "{\"id\":\"1.20.1\"}"));
        var clientSha1 = Sha1Hex(clientBytes);
        var libBytes = CreateZipBytes(("lib.txt", "ok"));
        var libSha1 = Sha1Hex(libBytes);
        var nativeBytes = CreateZipBytes(("test.dll", "dll"));
        var nativeSha1 = Sha1Hex(nativeBytes);
        var assetBytes = Encoding.UTF8.GetBytes("hello-asset");
        var assetSha1 = Sha1Hex(assetBytes);
        var indexBytes = Encoding.UTF8.GetBytes("{\"objects\":{\"lang/zh_cn.json\":{\"hash\":\"" + assetSha1 + "\",\"size\":" + assetBytes.Length + "}}}");
        var indexSha1 = Sha1Hex(indexBytes);

        // Pre-create a local Forge processor-style library with explicit empty URL.
        var localGenJar = Path.Combine(gameDir, "libraries", "net", "minecraftforge", "client-extra", "1.0", "client-extra-1.0.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(localGenJar)!);
        File.WriteAllBytes(localGenJar, CreateZipBytes(("extra.txt", "local")));

        File.WriteAllText(Path.Combine(verDir, "1.20.1-test.json"), $$"""
        {
          "id": "1.20.1-test",
          "mainClass": "net.minecraft.client.main.Main",
          "downloads": { "client": { "url": "https://example.test/client.jar", "sha1": "{{clientSha1}}", "size": {{clientBytes.Length}} } },
          "assetIndex": { "id": "5", "url": "https://example.test/5.json", "sha1": "{{indexSha1}}", "size": {{indexBytes.Length}} },
          "libraries": [
            { "name": "com.example:lib:1.0", "downloads": { "artifact": { "url": "https://example.test/lib.jar", "sha1": "{{libSha1}}", "size": {{libBytes.Length}}, "path": "com/example/lib/1.0/lib-1.0.jar" } } },
            { "name": "com.example:nat:1.0", "natives": { "windows": "natives-windows" }, "downloads": { "classifiers": { "natives-windows": { "url": "https://example.test/nat.jar", "sha1": "{{nativeSha1}}", "size": {{nativeBytes.Length}}, "path": "com/example/nat/1.0/nat-1.0-natives-windows.jar" } } } },
            { "name": "net.minecraftforge:client-extra:1.0", "downloads": { "artifact": { "url": "", "path": "net/minecraftforge/client-extra/1.0/client-extra-1.0.jar" } } },
            { "name": "org.jackhuang.hmcl:transformer-discovery-service:1.0" }
          ]
        }
        """);

        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["https://example.test/client.jar"] = clientBytes,
            ["https://example.test/lib.jar"] = libBytes,
            ["https://example.test/nat.jar"] = nativeBytes,
            ["https://example.test/5.json"] = indexBytes,
            [$"https://resources.download.minecraft.net/{assetSha1[..2]}/{assetSha1}"] = assetBytes
        };

        var settingsStore = new SettingsStore(Path.Combine(dir, "settings.json"));
        await settingsStore.LoadAsync();
        var dlSettings = new DownloadSettingsStore(settingsStore, Path.Combine(dir, "settings.json"));
        await dlSettings.SaveAsync(new LauncherDownloadSettings { FileSource = DownloadPolicy.PreferOfficial });

        using var transport = new DownloadTransport(new MapHttpHandler(files), Path.Combine(dir, "dl.log"));
        var completion = new HmclCompletionService(transport, dlSettings);
        var resolved = HmclManifestLoader.LoadAndResolve(gameDir, "1.20.1-test");
        await completion.EnsureCompleteAsync(resolved, integrityCheck: false, null, CancellationToken.None);

        Assert(File.Exists(resolved.PrimaryJarPath), "Client jar should be downloaded.");
        Assert(File.Exists(Path.Combine(gameDir, "libraries", "com", "example", "lib", "1.0", "lib-1.0.jar")), "Library jar should be downloaded.");
        Assert(File.Exists(Path.Combine(gameDir, "libraries", "com", "example", "nat", "1.0", "nat-1.0-natives-windows.jar")), "Native classifier jar should be downloaded.");
        Assert(File.Exists(Path.Combine(gameDir, "libraries", "org", "jackhuang", "hmcl", "transformer-discovery-service", "1.0", "transformer-discovery-service-1.0.jar")),
            "Embedded HMCLTransformerDiscoveryService jar should be extracted.");
        Assert(File.Exists(Path.Combine(gameDir, "assets", "objects", assetSha1[..2], assetSha1)), "Asset object should be downloaded.");
    }

    private static async Task CheckRealJvmEndToEndLaunchAsync(string dir)
    {
        var javac = FindOnPath("javac.exe");
        var java = FindOnPath("java.exe");
        if (javac is null || java is null)
        {
            Console.WriteLine("SKIP: real JVM launch test (javac/java not found on PATH).");
            return;
        }

        var srcDir = Path.Combine(dir, "stub-src");
        var clsDir = Path.Combine(dir, "stub-cls");
        var gameDir = Path.Combine(dir, "game");
        var verDir = Path.Combine(gameDir, "versions", "1.20.1 Stub Pack");
        Directory.CreateDirectory(Path.Combine(srcDir, "net", "minecraft", "client", "main"));
        Directory.CreateDirectory(clsDir);
        Directory.CreateDirectory(verDir);

        File.WriteAllText(Path.Combine(srcDir, "net", "minecraft", "client", "main", "Main.java"), """
            package net.minecraft.client.main;
            public class Main {
                public static void main(String[] args) {
                    System.out.println("[12:00:01] [Render thread/INFO]: LWJGL Version: 3.3.1");
                    System.out.println("INST_NAME=" + System.getenv("INST_NAME"));
                    System.out.println("JAVA_UUID=" + java.util.UUID.nameUUIDFromBytes("OfflinePlayer:ChocoPlayer".getBytes(java.nio.charset.StandardCharsets.UTF_8)).toString().replace("-", ""));
                    for (int i = 0; i < args.length; i++) {
                        System.out.println("ARG:" + args[i]);
                    }
                    for (String a : args) {
                        if ("--simulate-oom".equals(a)) {
                            System.err.println("java.lang.OutOfMemoryError: Java heap space");
                            System.exit(1);
                        }
                    }
                }
            }
            """);

        var compile = Process.Start(new ProcessStartInfo(javac, $"-d \"{clsDir}\" \"{Path.Combine(srcDir, "net", "minecraft", "client", "main", "Main.java")}\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        })!;
        await compile.WaitForExitAsync();
        Assert(compile.ExitCode == 0, $"javac failed: {await compile.StandardError.ReadToEndAsync()}");

        var jarPath = Path.Combine(verDir, "1.20.1 Stub Pack.jar");
        using (var zip = ZipFile.Open(jarPath, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(Path.Combine(clsDir, "net", "minecraft", "client", "main", "Main.class"), "net/minecraft/client/main/Main.class");
            var ve = zip.CreateEntry("version.json");
            using var w = new StreamWriter(ve.Open());
            w.Write("{\"id\":\"1.20.1\"}");
        }

        File.WriteAllText(Path.Combine(verDir, "1.20.1 Stub Pack.json"), """
        {
          "id": "1.20.1 Stub Pack",
          "type": "release",
          "mainClass": "net.minecraft.client.main.Main",
          "assetIndex": { "id": "5" },
          "arguments": {
            "jvm": ["-Djava.library.path=${natives_directory}", "-cp", "${classpath}"],
            "game": ["--username", "${auth_player_name}", "--uuid", "${auth_uuid}", "--accessToken", "${auth_access_token}", "--gameDir", "${game_directory}"]
          },
          "libraries": []
        }
        """);

        var cfgDir = Path.Combine(dir, "cfg");
        var libStore = new JsonInstanceLibraryStore(Path.Combine(cfgDir, "library.json"), Path.Combine(cfgDir, "legacy.json"));
        var catalog = new InstanceCatalog(libStore, new InstanceScanner());
        await catalog.AddFoldersAsync([gameDir]);
        var instances = await catalog.LoadAsync();
        var inst = instances.Single(i => i.VersionFolderName == "1.20.1 Stub Pack");

        var settingsStore = new SettingsStore(Path.Combine(cfgDir, "settings.json"));
        await settingsStore.LoadAsync();
        var dlSettings = new DownloadSettingsStore(settingsStore, Path.Combine(cfgDir, "settings.json"));
        var javaMgr = new JavaManager(settingsStore);
        var addedJava = await javaMgr.AddOrGetAsync(java);
        Assert(addedJava is not null, "Could not register local java.exe.");

        var instSettings = catalog.GetSettings(inst);
        instSettings.SkipFileCheck = true;
        instSettings.MemoryMode = MemoryMode.Custom;
        instSettings.MemoryMb = 512;
        instSettings.JavaPreference = new JavaPreferenceExist(addedJava!.Installation.JavaExePath);
        instSettings.AutoJoinServer = "mc.local:25565";
        await catalog.SaveSettingsAsync(inst, instSettings);

        using var transport = new DownloadTransport(new MapHttpHandler([]), Path.Combine(cfgDir, "dl.log"));
        var launchService = new GameLaunchService(catalog, javaMgr, transport, dlSettings,
            Path.Combine(cfgDir, "logs"), Path.Combine(cfgDir, "launch-state.json"));

        var auth = HmclAuthInfo.CreateOffline("ChocoPlayer");
        var done = new TaskCompletionSource();
        var session = launchService.StartLaunch(inst, auth, preferJavaw: false, onCompleted: _ => done.TrySetResult());
        await done.Task.WaitAsync(TimeSpan.FromSeconds(20));

        var logText = session.GetAllLogText();
        Assert(session.Stage == LaunchStage.Exited && session.ExitType == GameExitType.Normal && session.ExitCode == 0,
            $"Real JVM normal launch failed: stage={session.Stage}, type={session.ExitType}, code={session.ExitCode}, err={session.ErrorMessage}\n{logText}");
        Assert(logText.Contains("ARG:ChocoPlayer", StringComparison.Ordinal), "Username arg not received by JVM.");
        Assert(logText.Contains($"ARG:{auth.CompactUuid}", StringComparison.Ordinal), "UUID arg not received by JVM.");
        Assert(logText.Contains($"JAVA_UUID={auth.CompactUuid}", StringComparison.Ordinal), "C# offline UUID did not match Java UUID.nameUUIDFromBytes!");
        Assert(logText.Contains("ARG:--quickPlayMultiplayer", StringComparison.Ordinal) && logText.Contains("ARG:mc.local:25565", StringComparison.Ordinal),
            "1.20.1 QuickPlay args not received.");
        Assert(logText.Contains("INST_NAME=1.20.1 Stub Pack", StringComparison.Ordinal), "INST_NAME env var not received.");
        Assert(!logText.Contains(auth.AccessToken, StringComparison.Ordinal) && logText.Contains("ARG:<access token>", StringComparison.Ordinal),
            "Access token was leaked in session logs!");
        Assert(session.LogFilePath is not null && File.Exists(session.LogFilePath)
            && !File.ReadAllText(session.LogFilePath).Contains(auth.AccessToken, StringComparison.Ordinal),
            "Log file missing or leaked access token!");
        Assert(catalog.GetLastLaunchedAt(inst) is not null, "LastLaunchedAt was not recorded.");

        // Simulated OOM crash launch -> ApplicationError + OUT_OF_MEMORY diagnosis
        instSettings.GameArgs = "--simulate-oom";
        await catalog.SaveSettingsAsync(inst, instSettings);
        var crashDone = new TaskCompletionSource();
        var crashSession = launchService.StartLaunch(inst, auth, preferJavaw: false, onCompleted: _ => crashDone.TrySetResult());
        await crashDone.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert(crashSession.Stage == LaunchStage.Failed && crashSession.ExitType == GameExitType.ApplicationError,
            $"Expected crash failure, got {crashSession.Stage}/{crashSession.ExitType}.");
        Assert(crashSession.Diagnoses.Any(d => d.RuleId == "OUT_OF_MEMORY"),
            "Crash diagnosis did not detect simulated OutOfMemoryError.");
    }

    private static byte[] CreateZipBytes(params (string Name, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                w.Write(content);
            }
        }
        return ms.ToArray();
    }

    private static string Sha1Hex(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var part in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(part.Trim(), fileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("HMCL launch check failed: " + message);
    }

    private static async Task CheckMicrosoftOAuthPipelineAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        Assert(MicrosoftOAuthConfig.ApplicationClientId == "b54ceced-a716-4a8e-8005-e8a3e862de0f", "Unexpected Microsoft ApplicationClientId.");
        Assert(MicrosoftOAuthConfig.DeviceCodeEndpoint.Contains("/consumers/", StringComparison.Ordinal), "Personal MSA endpoint must use /consumers.");

        // DPAPI round-trip
        const string secret = "super-secret-refresh-token-value";
        var cipher = DpapiSecretProtector.Protect(secret);
        Assert(!string.IsNullOrWhiteSpace(cipher) && !cipher.Contains(secret, StringComparison.Ordinal), "DPAPI ciphertext must not expose plaintext.");
        Assert(DpapiSecretProtector.Unprotect(cipher) == secret, "DPAPI unprotect failed to restore secret.");
        Assert(DpapiSecretProtector.Unprotect("not-valid-base64!!!") is null, "Invalid DPAPI payload must return null.");

        // Scenario A: DeviceCode (pending -> slow_down -> 200) -> XBL -> XSTS -> login_with_xbox (403 Forbidden)
        var tokenPollAttempt = 0;
        var forbiddenHandler = new DelegateHttpHandler(async (req, ct) =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            var body = req.Content is null ? string.Empty : await req.Content.ReadAsStringAsync(ct);

            if (url == MicrosoftOAuthConfig.DeviceCodeEndpoint)
            {
                Assert(body.Contains("client_id=b54ceced-a716-4a8e-8005-e8a3e862de0f", StringComparison.Ordinal), "devicecode missing client_id.");
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """
                    {"device_code":"dev-code-1","user_code":"ABCD1234","verification_uri":"https://www.microsoft.com/link","expires_in":900,"interval":1}
                    """);
            }
            if (url == MicrosoftOAuthConfig.TokenEndpoint)
            {
                tokenPollAttempt++;
                if (tokenPollAttempt == 1)
                    return DelegateHttpHandler.Json(HttpStatusCode.BadRequest, """{"error":"authorization_pending"}""");
                if (tokenPollAttempt == 2)
                    return DelegateHttpHandler.Json(HttpStatusCode.BadRequest, """{"error":"slow_down"}""");
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """
                    {"access_token":"ms-access-1","refresh_token":"ms-refresh-1","expires_in":3600}
                    """);
            }
            if (url == MicrosoftOAuthConfig.XboxLiveAuthenticateEndpoint)
            {
                using var doc = JsonDocument.Parse(body);
                var rps = doc.RootElement.GetProperty("Properties").GetProperty("RpsTicket").GetString();
                Assert(rps == "d=ms-access-1", $"Xbox Live RpsTicket must use d= prefix, got {rps}");
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """
                    {"Token":"xbl-token-1","DisplayClaims":{"xui":[{"uhs":"uhs-user-999"}]}}
                    """);
            }
            if (url == MicrosoftOAuthConfig.XstsAuthorizeEndpoint)
            {
                using var doc = JsonDocument.Parse(body);
                Assert(doc.RootElement.GetProperty("RelyingParty").GetString() == "rp://api.minecraftservices.com/", "XSTS RelyingParty mismatch.");
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """
                    {"Token":"xsts-token-1","DisplayClaims":{"xui":[{"uhs":"uhs-user-999"}]}}
                    """);
            }
            if (url == MicrosoftOAuthConfig.MinecraftLoginWithXboxEndpoint)
            {
                using var doc = JsonDocument.Parse(body);
                Assert(doc.RootElement.GetProperty("identityToken").GetString() == "XBL3.0 x=uhs-user-999;xsts-token-1", "Minecraft identityToken mismatch.");
                return DelegateHttpHandler.Json(HttpStatusCode.Forbidden, """
                    {"path":"/authentication/login_with_xbox","error":"FORBIDDEN"}
                    """);
            }
            throw new InvalidOperationException($"Unexpected URL in 403 test: {url}");
        });

        using (var auth403 = new MicrosoftAuthService(forbiddenHandler, (_, _) => Task.CompletedTask))
        {
            var prompt = await auth403.RequestDeviceCodeAsync();
            Assert(prompt.UserCode == "ABCD1234", "Device code prompt mismatch.");
            var tokens = await auth403.PollDeviceCodeTokenAsync(prompt);
            Assert(tokenPollAttempt == 3 && tokens.AccessToken == "ms-access-1", "Device code polling failed to handle pending/slow_down.");
            var result403 = await auth403.CompleteChainFromMicrosoftTokenAsync(tokens);
            Assert(result403.Outcome == MicrosoftAuthOutcome.LoginWithXboxForbidden, $"Expected LoginWithXboxForbidden, got {result403.Outcome}");
            Assert(result403.IsOAuthToXstsVerified, "OAuth -> XBL -> XSTS must be marked verified on 403.");
            Assert(result403.LoginWithXboxStatusCode == 403, "Expected HTTP 403 status code.");
        }

        // Scenario B: XSTS XErr 2148916233 maps to helpful Xbox profile error
        var xerrHandler = new DelegateHttpHandler(async (req, ct) =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            _ = req.Content is null ? string.Empty : await req.Content.ReadAsStringAsync(ct);
            if (url == MicrosoftOAuthConfig.XboxLiveAuthenticateEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"Token":"xbl-1","DisplayClaims":{"xui":[{"uhs":"uhs-1"}]}}""");
            if (url == MicrosoftOAuthConfig.XstsAuthorizeEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.Unauthorized, """{"XErr":2148916233,"Message":""}""");
            throw new InvalidOperationException($"Unexpected URL in XErr test: {url}");
        });
        using (var authXerr = new MicrosoftAuthService(xerrHandler, (_, _) => Task.CompletedTask))
        {
            var xerrResult = await authXerr.CompleteChainFromMicrosoftTokenAsync(new MicrosoftTokenResult("ms-1", "ref-1", 3600));
            Assert(xerrResult.Outcome == MicrosoftAuthOutcome.Failed && (xerrResult.ErrorDetail?.Contains("2148916233", StringComparison.Ordinal) ?? false),
                "XSTS XErr 2148916233 error mapping failed.");
        }

        // Scenario C: 200 OK full auth + DPAPI persistence + expired token auto-refresh + log redaction
        var refreshCount = 0;
        var fullHandler = new DelegateHttpHandler(async (req, ct) =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            var body = req.Content is null ? string.Empty : await req.Content.ReadAsStringAsync(ct);
            if (url == MicrosoftOAuthConfig.TokenEndpoint)
            {
                refreshCount++;
                Assert(body.Contains("grant_type=refresh_token", StringComparison.Ordinal), "Expected refresh_token grant.");
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"access_token":"ms-access-refreshed","refresh_token":"ms-refresh-2","expires_in":3600}""");
            }
            if (url == MicrosoftOAuthConfig.XboxLiveAuthenticateEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"Token":"xbl-ok","DisplayClaims":{"xui":[{"uhs":"uhs-ok"}]}}""");
            if (url == MicrosoftOAuthConfig.XstsAuthorizeEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"Token":"xsts-ok","DisplayClaims":{"xui":[{"uhs":"uhs-ok"}]}}""");
            if (url == MicrosoftOAuthConfig.MinecraftLoginWithXboxEndpoint)
            {
                var token = refreshCount == 0 ? "mc-secret-token-xyz" : "mc-refreshed-token-999";
                return DelegateHttpHandler.Json(HttpStatusCode.OK, $$"""{"access_token":"{{token}}","expires_in":86400}""");
            }
            if (url == MicrosoftOAuthConfig.MinecraftEntitlementsEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"items":[{"name":"game_minecraft"}]}""");
            if (url == MicrosoftOAuthConfig.MinecraftProfileEndpoint)
                return DelegateHttpHandler.Json(HttpStatusCode.OK, """{"id":"1122334455664777888899aabbccddee","name":"RealSteve"}""");
            throw new InvalidOperationException($"Unexpected URL in full auth test: {url}");
        });

        var settingsPath = Path.Combine(dir, "settings.json");
        var store = new SettingsStore(settingsPath);
        await store.LoadAsync();
        using var authFull = new MicrosoftAuthService(fullHandler, (_, _) => Task.CompletedTask);
        var mgr = new AccountManager(store, authFull);
        var initialResult = await authFull.CompleteChainFromMicrosoftTokenAsync(new MicrosoftTokenResult("ms-access-initial", "ms-refresh-1", 3600));
        Assert(initialResult.Outcome == MicrosoftAuthOutcome.Authenticated && initialResult.Profile?.Username == "RealSteve",
            "Full 200 OK Microsoft auth flow failed.");

        var savedAccount = await mgr.AddOrUpdateMicrosoftAccountAsync(
            initialResult.Profile!,
            initialResult.MicrosoftTokens!,
            initialResult.MinecraftAccessToken!,
            DateTimeOffset.UtcNow.AddHours(20),
            setActive: true);

        var rawSettings = await File.ReadAllTextAsync(settingsPath);
        Assert(!rawSettings.Contains("mc-secret-token-xyz", StringComparison.Ordinal)
            && !rawSettings.Contains("ms-refresh-1", StringComparison.Ordinal),
            "settings.json leaked plaintext Microsoft/Minecraft tokens!");

        var reloadedStore = new SettingsStore(settingsPath);
        await reloadedStore.LoadAsync();
        var reloadedMgr = new AccountManager(reloadedStore, authFull);
        Assert(reloadedMgr.ActiveAccount?.Kind == AccountKind.Microsoft && reloadedMgr.ActiveAccount.Username == "RealSteve",
            "Microsoft account did not round-trip from settings.json.");
        var cachedAuth = await reloadedMgr.ResolveAuthInfoAsync(reloadedMgr.ActiveAccount!);
        Assert(cachedAuth.AccessToken == "mc-secret-token-xyz" && refreshCount == 0,
            "Non-expired Microsoft account should reuse cached DPAPI token without refreshing.");

        // Force expiration and verify automatic refresh
        savedAccount.MinecraftTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        await store.SaveAccountsAsync(new AccountSettings { SelectedAccountId = savedAccount.Id, Accounts = [savedAccount] });
        var refreshedAuth = await mgr.ResolveAuthInfoAsync(savedAccount);
        Assert(refreshCount == 1 && refreshedAuth.AccessToken == "mc-refreshed-token-999",
            "Expired Microsoft account did not refresh tokens.");

        var redactedCmd = HmclCommandBuilder.FormatRedacted(["java", "--accessToken", refreshedAuth.AccessToken], refreshedAuth.AccessToken);
        Assert(!redactedCmd.Contains("mc-refreshed-token-999", StringComparison.Ordinal) && redactedCmd.Contains("<access token>", StringComparison.Ordinal),
            "Microsoft access token was not redacted in command line.");
    }

    private sealed class DelegateHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);

        public static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class MapHttpHandler(Dictionary<string, byte[]> map) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
            if (map.TryGetValue(url, out var data))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
