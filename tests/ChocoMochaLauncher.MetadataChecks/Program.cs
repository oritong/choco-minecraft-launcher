using System.IO;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using ChocoMochaLauncher.Services.Java;
using ChocoMochaLauncher.Services.Launch;
using SkiaSharp;

namespace ChocoMochaLauncher.MetadataChecks;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var root = Path.Combine(Path.GetTempPath(), "CmlMetadataChecks", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            Check(root, "forge-client-version", """
                {"id":"pack-name","clientVersion":"1.20.1","arguments":{"game":["--fml.forgeVersion","47.4.6","--fml.mcVersion","1.20.1"]},"libraries":[{"name":"net.minecraftforge:fmlloader:1.20.1-47.4.6"}]}
                """, "1.20.1", "Forge", "47.4.6", null);
            Check(root, "gto-client-version", """
                {"id":"1.20.1 forge [GTO] GregTech Odyssey","clientVersion":"1.20.1","arguments":{"game":["--fml.forgeVersion","47.4.6","--fml.mcVersion","1.20.1"]},"libraries":[{"name":"net.minecraftforge:fmlloader:1.20.1-47.4.6"}]}
                """, "1.20.1", "Forge", "47.4.6", null);
            Check(root, "neoforge-client-version", """
                {"id":"pack","clientVersion":"1.21.1","arguments":{"game":["--fml.neoForgeVersion","21.1.247","--fml.fmlVersion","4.0.43"]},"libraries":[{"name":"net.neoforged.fancymodloader:loader:4.0.43"}]}
                """, "1.21.1", "NeoForge", "21.1.247", null);
            Check(root, "neoforge-1.20.1", """
                {"id":"pack","libraries":[{"name":"net.neoforged:forge:1.20.1-47.1.106"}],"arguments":{"game":["--fml.forgeVersion","47.1.106"]}}
                """, "1.20.1", "NeoForge", "47.1.106", null);
            Check(root, "forge-old-fmlloader", """
                {"id":"pack","libraries":[{"name":"net.minecraftforge:fmlloader:1.20.1-47.4.6"}]}
                """, "1.20.1", "Forge", "47.4.6", null);
            Check(root, "fabric-inherits", """
                {"id":"fabric-profile","inheritsFrom":"1.20.1","libraries":[{"name":"net.fabricmc:fabric-loader:0.16.10"}]}
                """, "1.20.1", "Fabric", "0.16.10", null);
            Check(root, "quilt-inherits", """
                {"id":"quilt-profile","inheritsFrom":"1.20.1","libraries":[{"name":"org.quiltmc:quilt-loader:0.27.1"}]}
                """, "1.20.1", "Quilt", "0.27.1", null);
            Check(root, "liteloader", """
                {"id":"liteloader-profile","libraries":[{"name":"com.mumfrey:liteloader:1.12.2"}]}
                """, "1.12.2", "LiteLoader", "1.12.2", null);
            Check(root, "optifine-only", """
                {"id":"profile","libraries":[{"name":"optifine:OptiFine:1.20.1_HD_U_I6"}]}
                """, "1.20.1", "原版", null, "1.20.1_HD_U_I6");
            Check(root, "hmcl-forge-patches", """
                {"id":"profile","patches":[{"id":"game","version":"1.12.2"},{"id":"forge","version":"14.23.5.2859"}]}
                """, "1.12.2", "Forge", "14.23.5.2859", null);
            Check(root, "vanilla-id", """{"id":"1.7.10"}""", "1.7.10", "原版", null, null);
            Check(root, "pack-name-forge", """{"id":"1.20.1 forge [GTO]GregTech Odyssey"}""", "1.20.1", "原版", null, null);
            CheckKind(root, "fool-kind", """{"id":"24w14potato","type":"fool"}""", InstanceVersionKind.AprilFools);
            CheckKind(root, "snapshot-kind", """{"id":"24w12a","type":"snapshot"}""", InstanceVersionKind.Snapshot);
            CheckKind(root, "old-kind", """{"id":"1.2.5","type":"old_beta","releaseTime":"2012-03-29T00:00:00+00:00"}""", InstanceVersionKind.Old);
            CheckBroken(root);
            CheckMissingParent(root);
            CheckParentChain(root);
            CheckLoaderArtifactPaths();
            await CheckLegacyForgeInstallAsync(Path.Combine(root, "forge-installer"));
            await CheckModernForgeMappingsProcessorAsync(Path.Combine(root, "forge-modern"));
            CheckDownloadMirrors();
            await CheckCurseForgeRangeDownloadsAsync(Path.Combine(root, "downloads"));
            CheckLauncherPaths(root);
            CheckLegacyMigration(root);
            await CheckJavaRuntimeAsync(Path.Combine(root, "java-runtime"));
            await CheckVsCodeLocatorAsync(Path.Combine(root, "vscode-locator"));
            await CheckAppearanceSettingsAsync(Path.Combine(root, "appearance"));
            await CheckCommunityImagesAsync(Path.Combine(root, "images"));
            await HmclLaunchCoreChecks.RunAllAsync(Path.Combine(root, "hmcl-launch"));
            await CheckGameInstallAssetsAndRulesAsync(Path.Combine(root, "game-install"));
            await CheckOptiFineClassAndInstallAsync(Path.Combine(root, "optifine"));
            await CheckModpackWithLoaderAndCurseForgeAsync(Path.Combine(root, "modpack-loader"));
            await CheckLauncherSettingsAndWiringAsync(Path.Combine(root, "launcher-settings"));
            await CheckDownloadQueuePersistenceAndRangeResumeAsync(Path.Combine(root, "queue-persist"));
            await CheckInstanceResourceManagerAsync(Path.Combine(root, "instance-resources"));
            if (args.Contains("--live-image", StringComparer.OrdinalIgnoreCase))
                await CheckLiveWebPAsync(Path.Combine(root, "live-image"));
            if (args.Contains("--live-oauth-preflight", StringComparer.OrdinalIgnoreCase))
                await CheckLiveOAuthPreflightAsync();
            if (args.Contains("--live-oauth", StringComparer.OrdinalIgnoreCase))
                await CheckLiveOAuthInteractiveAsync();
            Console.WriteLine("PASS: metadata fixtures, HMCL launch core (incl. real JVM E2E), Microsoft OAuth/XBL/XSTS/DPAPI checks, Java discovery/settings/selection, VS Code detection/settings, launcher settings/wiring, persistent Range download queue, instance resource management, legacy migration, CurseForge mirror/range/slow fallback and WebP/PNG/JPEG image caching.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (IOException) { }
        }
    }

    private static void CheckLoaderArtifactPaths()
    {
        var method = typeof(LoaderInstallService).GetMethod("MavenPath", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Loader Maven path helper was not found.");
        var ordinary = (string)method.Invoke(null, ["net.example:processor:1.2.3"])!;
        var classifier = (string)method.Invoke(null, ["net.example:processor:1.2.3:all"])!;
        var zip = (string)method.Invoke(null, ["net.example:config:1.2.3@zip"])!;
        Require(ordinary == "net/example/processor/1.2.3/processor-1.2.3.jar", "loader-maven-path", "ordinary", ordinary,
            "net/example/processor/1.2.3/processor-1.2.3.jar");
        Require(classifier == "net/example/processor/1.2.3/processor-1.2.3-all.jar", "loader-maven-path", "classifier", classifier,
            "net/example/processor/1.2.3/processor-1.2.3-all.jar");
        Require(zip == "net/example/config/1.2.3/config-1.2.3.zip", "loader-maven-path", "zip", zip,
            "net/example/config/1.2.3/config-1.2.3.zip");

        var neoForgeUri = typeof(LoaderInstallService).GetMethod("NeoForgeInstallerUri", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("NeoForge installer URI helper was not found.");
        var modern = (string)neoForgeUri.Invoke(null, ["1.21.1", "21.1.265"])!;
        var legacy = (string)neoForgeUri.Invoke(null, ["1.20.1", "1.20.1-47.1.106"])!;
        Require(modern == "https://maven.neoforged.net/releases/net/neoforged/neoforge/21.1.265/neoforge-21.1.265-installer.jar",
            "neoforge-installer-uri", "modern", modern,
            "https://maven.neoforged.net/releases/net/neoforged/neoforge/21.1.265/neoforge-21.1.265-installer.jar");
        Require(legacy == "https://maven.neoforged.net/releases/net/neoforged/forge/1.20.1-47.1.106/forge-1.20.1-47.1.106-installer.jar",
            "neoforge-installer-uri", "1.20.1", legacy,
            "https://maven.neoforged.net/releases/net/neoforged/forge/1.20.1-47.1.106/forge-1.20.1-47.1.106-installer.jar");
    }

    private static async Task CheckLegacyForgeInstallAsync(string testRoot)
    {
        var gameRoot = Path.Combine(testRoot, "game");
        var versions = Path.Combine(gameRoot, "versions");
        var baseVersionDirectory = Path.Combine(versions, "1.12.2");
        Directory.CreateDirectory(baseVersionDirectory);
        await File.WriteAllTextAsync(Path.Combine(baseVersionDirectory, "1.12.2.json"), "{\"id\":\"1.12.2\"}");

        var universalBytes = "legacy forge universal"u8.ToArray();
        var runtimeBytes = "runtime library payload"u8.ToArray();
        var runtimeHash = Convert.ToHexString(SHA1.HashData(runtimeBytes)).ToLowerInvariant();
        var runtimePath = "example/runtime/1.0/runtime-1.0.jar";
        var universalPath = "net/minecraftforge/forge/1.12.2-14.23.5.2859/forge-1.12.2-14.23.5.2859-universal.jar";
        var profile = new JsonObject
        {
            ["install"] = new JsonObject
            {
                ["minecraft"] = "1.12.2",
                ["filePath"] = universalPath,
                ["path"] = "net.minecraftforge:forge:1.12.2-14.23.5.2859:universal"
            },
            ["versionInfo"] = new JsonObject
            {
                ["id"] = "1.12.2-forge-14.23.5.2859",
                ["mainClass"] = "net.minecraft.launchwrapper.Launch",
                ["libraries"] = new JsonArray
                {
                    new JsonObject { ["name"] = "net.minecraftforge:forge:1.12.2-14.23.5.2859:universal" },
                    new JsonObject
                    {
                        ["name"] = "example:runtime:1.0",
                        ["downloads"] = new JsonObject
                        {
                            ["artifact"] = new JsonObject
                            {
                                ["url"] = "https://maven.minecraftforge.net/" + runtimePath,
                                ["path"] = runtimePath,
                                ["sha1"] = runtimeHash,
                                ["size"] = runtimeBytes.Length
                            }
                        }
                    }
                }
            }
        };
        var installerBytes = CreateInstallerArchive(profile, universalPath, universalBytes);
        var handler = new FakeForgeInstallHandler(installerBytes, runtimePath, runtimeBytes);
        using var transport = new DownloadTransport(handler, Path.Combine(testRoot, "download.log"));
        var settings = new DownloadSettingsStore(Path.Combine(testRoot, "settings.json"));
        await settings.LoadAsync();
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);
        var versionsCatalog = new VersionCatalog(transport, settings, Path.Combine(testRoot, "cache"));
        var queue = new DownloadQueue(Path.Combine(testRoot, "queue.log"));
        var games = new GameInstallService(versionsCatalog, transport, settings, catalog, queue);
        var service = new LoaderInstallService(versionsCatalog, transport, settings, games, catalog, queue);
        var minecraft = new MinecraftVersionEntry("1.12.2", "release", DateTimeOffset.UtcNow,
            new Uri("https://example.invalid/version.json"), null, true);
        var loader = new LoaderVersionEntry("Forge", "14.23.5.2859", true, "1.12.2",
            InstallerUri: "https://example.invalid/forge-installer.jar");

        var result = await service.InstallAsync(new LoaderInstallRequest(gameRoot, minecraft, loader, "1.12.2 Forge"));
        var versionJsonPath = Path.Combine(result.Directory, "1.12.2 Forge.json");
        using var versionDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(versionJsonPath));
        Require(versionDocument.RootElement.GetProperty("id").GetString() == "1.12.2 Forge", "legacy-forge-install", "profile-id",
            versionDocument.RootElement.GetProperty("id").GetString(), "1.12.2 Forge");
        Require(versionDocument.RootElement.GetProperty("inheritsFrom").GetString() == "1.12.2", "legacy-forge-install", "inheritsFrom",
            versionDocument.RootElement.GetProperty("inheritsFrom").GetString(), "1.12.2");
        Require(File.ReadAllBytes(Path.Combine(gameRoot, "libraries", universalPath)).SequenceEqual(universalBytes),
            "legacy-forge-install", "universal-jar", "extracted", "extracted");
        Require(File.ReadAllBytes(Path.Combine(gameRoot, "libraries", runtimePath)).SequenceEqual(runtimeBytes),
            "legacy-forge-install", "versionInfo-library", "downloaded", "downloaded");
        var draftsDirectory = Path.Combine(gameRoot, ".choco", "drafts");
        var draftEntries = Directory.Exists(draftsDirectory) ? Directory.EnumerateFileSystemEntries(draftsDirectory).ToArray() : [];
        var cleanCommit = Directory.Exists(result.Directory) && draftEntries.Length == 0;
        Require(cleanCommit, "legacy-forge-install", "atomic-commit",
            $"result={Directory.Exists(result.Directory)}, drafts={string.Join(",", draftEntries)}", "committed without draft");
    }

    private static byte[] CreateInstallerArchive(JsonObject profile, string embeddedPath, byte[] embeddedBytes)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var profileEntry = archive.CreateEntry("install_profile.json");
            using (var stream = profileEntry.Open())
            using (var writer = new StreamWriter(stream)) writer.Write(profile.ToJsonString());
            var universalEntry = archive.CreateEntry(embeddedPath);
            using (var stream = universalEntry.Open()) stream.Write(embeddedBytes);
        }
        return memory.ToArray();
    }

    private static async Task CheckModernForgeMappingsProcessorAsync(string testRoot)
    {
        var gameRoot = Path.Combine(testRoot, "game");
        var baseVersionDirectory = Path.Combine(gameRoot, "versions", "1.20.1");
        Directory.CreateDirectory(baseVersionDirectory);
        await File.WriteAllTextAsync(Path.Combine(baseVersionDirectory, "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        await File.WriteAllBytesAsync(Path.Combine(baseVersionDirectory, "1.20.1.jar"), "fake client jar"u8.ToArray());

        var mappingBytes = "official mojang mappings"u8.ToArray();
        var mappingHash = Convert.ToHexString(SHA1.HashData(mappingBytes)).ToLowerInvariant();
        const string mappingCoordinate = "net.minecraft:client:1.20.1-20230612.114412:mappings@txt";
        var processorJar = CreateProcessorManifestJar();
        var processorHash = Convert.ToHexString(SHA1.HashData(processorJar)).ToLowerInvariant();
        var profile = new JsonObject
        {
            ["spec"] = 1,
            ["minecraft"] = "1.20.1",
            ["json"] = "version.json",
            ["libraries"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "example:processor:1.0",
                    ["downloads"] = new JsonObject
                    {
                        ["artifact"] = new JsonObject
                        {
                            ["path"] = "example/processor/1.0/processor-1.0.jar",
                            ["sha1"] = processorHash,
                            ["size"] = processorJar.Length
                        }
                    }
                }
            },
            ["data"] = new JsonObject
            {
                ["MOJMAPS"] = new JsonObject { ["client"] = $"[{mappingCoordinate}]" }
            },
            ["processors"] = new JsonArray
            {
                new JsonObject
                {
                    ["sides"] = new JsonArray("client"),
                    ["jar"] = "example:processor:1.0",
                    ["args"] = new JsonArray("--task", "DOWNLOAD_MOJMAPS", "--version", "1.20.1", "--side", "{SIDE}", "--output", "{MOJMAPS}")
                }
            }
        };
        var versionJson = new JsonObject
        {
            ["id"] = "forge-1.20.1-test",
            ["mainClass"] = "net.minecraft.client.main.Main",
            ["libraries"] = new JsonArray
            {
                new JsonObject { ["name"] = "net.minecraftforge:fmlloader:1.20.1-47.3.0" }
            }
        };
        var installerBytes = CreateModernInstallerArchive(profile, versionJson, new Dictionary<string, byte[]>
        {
            ["maven/example/processor/1.0/processor-1.0.jar"] = processorJar,
            ["maven/net/minecraftforge/fmlloader/1.20.1-47.3.0/fmlloader-1.20.1-47.3.0.jar"] = "loader library"u8.ToArray()
        });
        var minecraftJson = JsonSerializer.SerializeToUtf8Bytes(new
        {
            id = "1.20.1",
            downloads = new
            {
                client_mappings = new
                {
                    url = "https://example.invalid/mappings.txt",
                    sha1 = mappingHash,
                    size = mappingBytes.Length
                }
            }
        });
        var handler = new FakeModernForgeInstallHandler(installerBytes, minecraftJson, mappingBytes);
        using var transport = new DownloadTransport(handler, Path.Combine(testRoot, "download.log"));
        var settings = new DownloadSettingsStore(Path.Combine(testRoot, "settings.json"));
        await settings.LoadAsync();
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);
        var versionsCatalog = new VersionCatalog(transport, settings, Path.Combine(testRoot, "cache"));
        var queue = new DownloadQueue(Path.Combine(testRoot, "queue.log"));
        var games = new GameInstallService(versionsCatalog, transport, settings, catalog, queue);
        var service = new LoaderInstallService(versionsCatalog, transport, settings, games, catalog, queue);
        var minecraft = new MinecraftVersionEntry("1.20.1", "release", DateTimeOffset.UtcNow,
            new Uri("https://example.invalid/mc/1.20.1.json"), null, true);
        var loader = new LoaderVersionEntry("Forge", "47.3.0", true, "1.20.1",
            InstallerUri: "https://example.invalid/forge-installer.jar");

        var result = await service.InstallAsync(new LoaderInstallRequest(gameRoot, minecraft, loader, "1.20.1 Forge"));
        var mappingPath = Path.Combine(gameRoot, "libraries", "net", "minecraft", "client", "1.20.1-20230612.114412",
            "client-1.20.1-20230612.114412-mappings.txt");
        Require(File.ReadAllBytes(mappingPath).SequenceEqual(mappingBytes), "modern-forge-processor", "download-mojmaps-output",
            "downloaded and hash verified", "downloaded and hash verified");
        using var resultJson = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(result.Directory, "1.20.1 Forge.json")));
        Require(resultJson.RootElement.GetProperty("inheritsFrom").GetString() == "1.20.1", "modern-forge-processor", "inheritsFrom",
            resultJson.RootElement.GetProperty("inheritsFrom").GetString(), "1.20.1");
    }

    private static byte[] CreateProcessorManifestJar()
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var manifest = archive.CreateEntry("META-INF/MANIFEST.MF");
            using var writer = new StreamWriter(manifest.Open());
            writer.Write("Manifest-Version: 1.0\r\nMain-Class: com.example.FakeProcessor\r\n\r\n");
        }
        return memory.ToArray();
    }

    private static byte[] CreateModernInstallerArchive(JsonObject profile, JsonObject versionJson,
        IReadOnlyDictionary<string, byte[]> embeddedFiles)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var profileEntry = archive.CreateEntry("install_profile.json");
            using (var writer = new StreamWriter(profileEntry.Open())) writer.Write(profile.ToJsonString());
            var versionEntry = archive.CreateEntry("version.json");
            using (var writer = new StreamWriter(versionEntry.Open())) writer.Write(versionJson.ToJsonString());
            foreach (var (path, bytes) in embeddedFiles)
            {
                var entry = archive.CreateEntry(path);
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }
        return memory.ToArray();
    }

    private static void Check(string root, string name, string json, string? mc, string loader, string? loaderVersion, string? optiFine)
    {
        var directory = Path.Combine(root, name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name + ".json"), json);
        var actual = VersionMetadataParser.Parse(directory, name);
        Require(actual.MinecraftVersion == mc, name, nameof(actual.MinecraftVersion), actual.MinecraftVersion, mc);
        Require(actual.Loader == loader, name, nameof(actual.Loader), actual.Loader, loader);
        Require(actual.LoaderVersion == loaderVersion, name, nameof(actual.LoaderVersion), actual.LoaderVersion, loaderVersion);
        Require(actual.OptiFineVersion == optiFine, name, nameof(actual.OptiFineVersion), actual.OptiFineVersion, optiFine);
    }

    private static void CheckBroken(string root)
    {
        var folderPath = Path.Combine(root, "broken", "versions", "broken");
        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "broken.json"), "{");
        var folder = new GameFolder { Path = Path.Combine(root, "broken"), DisplayName = "broken" };
        var instance = new InstanceScanner().ScanAsync(folder).GetAwaiter().GetResult().Single();
        Require(instance.IsBroken && instance.MinecraftVersion is null && instance.VersionKind == InstanceVersionKind.Unknown,
            "broken", "IsBroken", instance.IsBroken, true);
    }

    private static void CheckMissingParent(string root)
    {
        var directory = Path.Combine(root, "missing-parent");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "missing-parent.json"), """{"id":"profile","inheritsFrom":"1.20.1","clientVersion":"1.20.1"}""");
        var actual = VersionMetadataParser.Parse(directory, "missing-parent");
        Require(actual.MinecraftVersion == "1.20.1", "missing-parent", "MinecraftVersion", actual.MinecraftVersion, "1.20.1");
    }

    private static void CheckParentChain(string root)
    {
        var versions = Path.Combine(root, "parent-chain", "versions");
        var childPath = Path.Combine(versions, "loader-profile");
        var parentPath = Path.Combine(versions, "1.20.1-forge-profile");
        var basePath = Path.Combine(versions, "1.20.1");
        Directory.CreateDirectory(childPath);
        Directory.CreateDirectory(parentPath);
        Directory.CreateDirectory(basePath);
        File.WriteAllText(Path.Combine(childPath, "loader-profile.json"), """{"id":"loader-profile","inheritsFrom":"1.20.1-forge-profile"}""");
        File.WriteAllText(Path.Combine(parentPath, "1.20.1-forge-profile.json"), """{"id":"1.20.1-forge-profile","inheritsFrom":"1.20.1","libraries":[{"name":"net.minecraftforge:fmlloader:1.20.1-47.4.6"}]}""");
        File.WriteAllText(Path.Combine(basePath, "1.20.1.json"), """{"id":"1.20.1","type":"release"}""");
        var actual = VersionMetadataParser.Parse(childPath, "loader-profile");
        Require(actual.MinecraftVersion == "1.20.1", "parent-chain", "MinecraftVersion", actual.MinecraftVersion, "1.20.1");
        Require(actual.Loader == "Forge" && actual.LoaderVersion == "47.4.6",
            "parent-chain", "loader", $"{actual.Loader} {actual.LoaderVersion}", "Forge 47.4.6");
    }

    private static void CheckKind(string root, string name, string json, InstanceVersionKind expected)
    {
        var directory = Path.Combine(root, name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name + ".json"), json);
        var actual = VersionMetadataParser.Parse(directory, name);
        Require(actual.VersionKind == expected, name, nameof(actual.VersionKind), actual.VersionKind, expected);
    }

    private static void CheckLauncherPaths(string root)
    {
        Require(Path.GetFullPath(LauncherPaths.ConfigDirectory) == Path.Combine(LauncherPaths.LauncherRoot, "CMLConfig"),
            "LauncherPaths", nameof(LauncherPaths.ConfigDirectory), LauncherPaths.ConfigDirectory, Path.Combine(LauncherPaths.LauncherRoot, "CMLConfig"));
        Require(Path.GetFullPath(LauncherPaths.VersionsDirectory) == Path.Combine(LauncherPaths.LauncherRoot, "versions"),
            "LauncherPaths", nameof(LauncherPaths.VersionsDirectory), LauncherPaths.VersionsDirectory, Path.Combine(LauncherPaths.LauncherRoot, "versions"));
        Require(LauncherPaths.DefaultGameFolderPath == LauncherPaths.LauncherRoot,
            "LauncherPaths", nameof(LauncherPaths.DefaultGameFolderPath), LauncherPaths.DefaultGameFolderPath, LauncherPaths.LauncherRoot);
    }

    private static void CheckDownloadMirrors()
    {
        var edge = new Uri("https://edge.forgecdn.net/files/8945/638/example.jar");
        var expected = new Uri("https://mediafilez.forgecdn.net/files/8945/638/example.jar");
        var proxy = new Uri("https://mod.mcimirror.top/files/8945/638/example.jar");
        Require(DownloadEndpoints.GetMirror(edge, DownloadCategory.Files) == expected,
            "download-mirrors", "forge-cdn", DownloadEndpoints.GetMirror(edge, DownloadCategory.Files), expected);
        var fallback = DownloadEndpoints.Candidates(edge, DownloadCategory.Files, DownloadPolicy.OfficialWithMirrorFallback);
        Require(fallback.SequenceEqual(new[] { edge, expected, proxy }),
            "download-mirrors", "forge-cdn-candidates", string.Join(" | ", fallback.Select(uri => uri.ToString())), string.Join(" | ", new[] { edge, expected, proxy }.Select(uri => uri.ToString())));
        var mirrorFirst = DownloadEndpoints.Candidates(edge, DownloadCategory.Files, DownloadPolicy.PreferMirror);
        Require(mirrorFirst.SequenceEqual(new[] { expected, proxy, edge }),
            "download-mirrors", "forge-cdn-prefer-mirror", string.Join(" | ", mirrorFirst.Select(uri => uri.ToString())), string.Join(" | ", new[] { expected, proxy, edge }.Select(uri => uri.ToString())));
        Require(DownloadEndpoints.Candidates(edge, DownloadCategory.Files, DownloadPolicy.PreferOfficial).SequenceEqual([edge]),
            "download-mirrors", "official-only-policy", "official candidate preserved", edge);
        var catalogUri = new Uri("https://mod.mcimirror.top/curseforge/v1/mods/search");
        Require(DownloadEndpoints.Candidates(catalogUri, DownloadCategory.Files, DownloadPolicy.PreferMirror).SequenceEqual([catalogUri]),
            "download-mirrors", "catalog-not-file-rewritten", "catalog URI preserved", catalogUri);
        Require(!DownloadEndpoints.IsCurseForgeFileUri(new Uri("https://example.com/files/not-curseforge.jar")),
            "download-mirrors", "untrusted-host-not-a-cf-file", false, true);
    }

    private static async Task CheckCurseForgeRangeDownloadsAsync(string root)
    {
        Directory.CreateDirectory(root);
        var payload = new byte[8 * 1024 * 1024];
        Random.Shared.NextBytes(payload);
        var sha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(payload)).ToLowerInvariant();
        var url = new Uri("https://edge.forgecdn.net/files/9295/922/large-test.jar");
        var destination = Path.Combine(root, "ranged.jar");
        var progress = new List<long>();
        var rangeHandler = new FakeCurseForgeRangeHandler(payload, supportsRanges: true);
        using (var transport = new DownloadTransport(rangeHandler, Path.Combine(root, "range.log")))
        {
            await transport.DownloadFileAsync(url, DownloadCategory.Files, DownloadPolicy.PreferMirror,
                destination, sha1, payload.Length, (received, _, _) => progress.Add(received));
        }

        Require(File.ReadAllBytes(destination).SequenceEqual(payload), "cf-ranges", "verified-content", true, true);
        Require(rangeHandler.RangeRequestCount == 3, "cf-ranges", "probe-and-two-segments", rangeHandler.RangeRequestCount, 3);
        Require(rangeHandler.MaximumConcurrentRangeRequests >= 2,
            "cf-ranges", "parallel-segments", rangeHandler.MaximumConcurrentRangeRequests, ">= 2");
        Require(rangeHandler.RequestHosts.All(host => host == "mediafilez.forgecdn.net"),
            "cf-ranges", "preferred-mirror-hosts", string.Join(",", rangeHandler.RequestHosts), "mediafilez.forgecdn.net");
        Require(rangeHandler.AuthenticatedRequestCount == 0,
            "cf-ranges", "no-api-key-on-file-hosts", rangeHandler.AuthenticatedRequestCount, 0);
        Require(progress.Count > 0 && progress[^1] == payload.Length,
            "cf-ranges", "final-progress", progress.LastOrDefault(), payload.Length);

        var unknownSizeDestination = Path.Combine(root, "unknown-size.jar");
        var unknownSizeHandler = new FakeCurseForgeRangeHandler(payload, supportsRanges: true);
        using (var transport = new DownloadTransport(unknownSizeHandler, Path.Combine(root, "unknown-size.log")))
        {
            await transport.DownloadFileAsync(url, DownloadCategory.Files, DownloadPolicy.PreferMirror,
                unknownSizeDestination, sha1, null, null);
        }
        Require(File.ReadAllBytes(unknownSizeDestination).SequenceEqual(payload),
            "cf-ranges", "unknown-size-content", true, true);
        Require(unknownSizeHandler.RangeRequestCount == 3,
            "cf-ranges", "probe-unknown-size", unknownSizeHandler.RangeRequestCount, 3);

        var fallbackDestination = Path.Combine(root, "sequential-fallback.jar");
        var noRangeHandler = new FakeCurseForgeRangeHandler(payload, supportsRanges: false);
        using (var transport = new DownloadTransport(noRangeHandler, Path.Combine(root, "fallback.log")))
        {
            await transport.DownloadFileAsync(url, DownloadCategory.Files, DownloadPolicy.PreferMirror,
                fallbackDestination, sha1, payload.Length, null);
        }
        Require(File.ReadAllBytes(fallbackDestination).SequenceEqual(payload),
            "cf-ranges", "sequential-fallback-content", true, true);
        Require(noRangeHandler.RangeRequestCount == 1 && noRangeHandler.SequentialRequestCount == 1,
            "cf-ranges", "unsupported-range-fallback", $"{noRangeHandler.RangeRequestCount} range / {noRangeHandler.SequentialRequestCount} sequential",
            "1 range probe / 1 sequential request");

        var smallPayload = new byte[1024 * 1024];
        Random.Shared.NextBytes(smallPayload);
        var smallHash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(smallPayload)).ToLowerInvariant();
        var smallDestination = Path.Combine(root, "small-slow-source.jar");
        var slowHandler = new FakeSlowThenFastFileHandler(smallPayload);
        using (var transport = new DownloadTransport(slowHandler, Path.Combine(root, "slow-source.log")))
        {
            await transport.DownloadFileAsync(url, DownloadCategory.Files, DownloadPolicy.OfficialWithMirrorFallback,
                smallDestination, smallHash, smallPayload.Length, null);
        }
        Require(File.ReadAllBytes(smallDestination).SequenceEqual(smallPayload),
            "cf-slow-fallback", "resumed-content", true, true);
        Require(slowHandler.RequestHosts.SequenceEqual(["edge.forgecdn.net", "mediafilez.forgecdn.net"]),
            "cf-slow-fallback", "small-file-source-switch", string.Join(" -> ", slowHandler.RequestHosts),
            "edge.forgecdn.net -> mediafilez.forgecdn.net");
        Require(slowHandler.ResumeRequestCount == 1,
            "cf-slow-fallback", "partial-resume", slowHandler.ResumeRequestCount, 1);
    }

    private static async Task CheckCommunityImagesAsync(string cacheDirectory)
    {
        var webp = CreateImage(SKEncodedImageFormat.Webp);
        var handler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(webp) { Headers = { ContentType = new MediaTypeHeaderValue("image/webp") } }
        });
        BitmapSourceCheck(await GetImageAsync(cacheDirectory, handler, "https://cdn.modrinth.com/data/test/icon.webp", 100), 100, "webp");
        Require(handler.Calls == 1 && handler.LastAuthorization is null, "image-webp", "request-count/no-auth", handler.Calls, 1);

        var diskCacheHandler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        BitmapSourceCheck(await GetImageAsync(cacheDirectory, diskCacheHandler, "https://cdn.modrinth.com/data/test/icon.webp", 100), 100, "webp-cache");
        Require(diskCacheHandler.Calls == 0, "image-cache", "disk-cache-hit", diskCacheHandler.Calls, 0);

        var png = CreateImage(SKEncodedImageFormat.Png);
        var pngHandler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(png) { Headers = { ContentType = new MediaTypeHeaderValue("image/png") } }
        });
        BitmapSourceCheck(await GetImageAsync(Path.Combine(cacheDirectory, "png"), pngHandler,
            "https://media.forgecdn.net/test/icon.png", 56), 56, "png");

        var wide = CreateImage(SKEncodedImageFormat.Png, 4, 2);
        var wideHandler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(wide) { Headers = { ContentType = new MediaTypeHeaderValue("image/png") } }
        });
        var wideBitmap = await GetImageAsync(Path.Combine(cacheDirectory, "wide"), wideHandler,
            "https://media.forgecdn.net/test/wide-icon.png", 100);
        BitmapSourceCheck(wideBitmap, 100, "wide-png");
        Require(AlphaAt(wideBitmap, 0, 0) == 0 && AlphaAt(wideBitmap, 50, 50) > 0,
            "wide-png", "full-image-letterbox", $"corner={AlphaAt(wideBitmap, 0, 0)}, center={AlphaAt(wideBitmap, 50, 50)}", "corner=0, center>0");

        var jpeg = CreateImage(SKEncodedImageFormat.Jpeg);
        var jpegHandler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(jpeg) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } }
        });
        BitmapSourceCheck(await GetImageAsync(Path.Combine(cacheDirectory, "jpeg"), jpegHandler,
            "https://edge.forgecdn.net/test/icon.jpg", 56), 56, "jpeg");

        var missingHandler = new FakeImageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using (var service = new CommunityImageService(Path.Combine(cacheDirectory, "missing"), missingHandler))
        {
            Require(await service.GetAsync("https://cdn.modrinth.com/data/missing/icon.webp", 100) is null,
                "image-404", "result", "bitmap", "<null>");
            Require(await service.GetAsync("https://cdn.modrinth.com/data/missing/icon.webp", 100) is null,
                "image-404", "negative-cache", "bitmap", "<null>");
        }
        Require(missingHandler.Calls == 1, "image-404", "negative-cache-count", missingHandler.Calls, 1);

        var deniedHandler = new FakeImageHandler(_ => throw new InvalidOperationException("The request should be rejected before HTTP."));
        using (var service = new CommunityImageService(Path.Combine(cacheDirectory, "denied"), deniedHandler))
            Require(await service.GetAsync("https://example.com/icon.webp", 100) is null, "image-host", "result", "bitmap", "<null>");
        Require(deniedHandler.Calls == 0, "image-host", "request-count", deniedHandler.Calls, 0);
    }

    private static async Task<BitmapSource> GetImageAsync(string cache, FakeImageHandler handler, string url, int size)
    {
        using var service = new CommunityImageService(cache, handler);
        return await service.GetAsync(url, size) ?? throw new InvalidOperationException($"Image was not decoded: {url}.");
    }

    private static void BitmapSourceCheck(BitmapSource image, int size, string fixture) =>
        Require(image.IsFrozen && image.PixelWidth == size && image.PixelHeight == size,
            fixture, "decoded-size/frozen", $"{image.PixelWidth}x{image.PixelHeight}, frozen={image.IsFrozen}", $"{size}x{size}, frozen=true");

    private static byte[] CreateImage(SKEncodedImageFormat format, int width = 2, int height = 2)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        bitmap.Erase(SKColors.CornflowerBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100) ?? throw new InvalidOperationException($"Could not encode {format} fixture.");
        return data.ToArray();
    }

    private static byte AlphaAt(BitmapSource image, int x, int y)
    {
        if (image.Format.BitsPerPixel != 32) throw new InvalidOperationException($"Unexpected test image pixel format: {image.Format}.");
        var pixels = new byte[image.PixelHeight * image.PixelWidth * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return pixels[(y * image.PixelWidth + x) * 4 + 3];
    }

    private static void CheckLegacyMigration(string root)
    {
        var oldRoot = Path.Combine(root, "old");
        var oldGame = Path.Combine(oldRoot, "game");
        Directory.CreateDirectory(Path.Combine(oldGame, "versions", "old-pack"));
        var oldId = Guid.NewGuid();
        var library = new InstanceLibrary();
        library.Folders.Add(new GameFolder { Id = oldId, Path = oldGame, DisplayName = "game", SortOrder = 0 });
        library.Instances[$"{oldId:N}/old-pack"] = new InstanceOverride { IsFavorite = true };
        File.WriteAllText(Path.Combine(oldRoot, "library.json"), JsonSerializer.Serialize(library));
        Directory.CreateDirectory(oldRoot);
        var config = Path.Combine(root, "new", "CMLConfig");
        Directory.CreateDirectory(Path.Combine(root, "new"));
        var newGame = Path.Combine(root, "new");
        var result = LegacyDataMigrator.MigrateIfNeeded(config, newGame, oldRoot);
        Require(result.KeptLegacyGameFolder, "legacy-migration", "KeptLegacyGameFolder", result.KeptLegacyGameFolder, true);
        var migrated = JsonSerializer.Deserialize<InstanceLibrary>(File.ReadAllText(Path.Combine(config, "library.json")),
            new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } })!;
        Require(migrated.Folders.Any(folder => folder.Id == oldId && folder.DisplayName == "旧版游戏目录（AppData）"),
            "legacy-migration", "old-folder", migrated.Folders.Any(folder => folder.Id == oldId), true);
        Require(File.Exists(Path.Combine(oldRoot, "library.json")), "legacy-migration", "source-retained", File.Exists(Path.Combine(oldRoot, "library.json")), true);

        var oldOnlyRoot = Path.Combine(root, "old-only");
        Directory.CreateDirectory(Path.Combine(oldOnlyRoot, "game", "versions", "legacy-instance"));
        var oldOnlyConfig = Path.Combine(root, "old-only-new", "CMLConfig");
        var oldOnlyNewGame = Path.Combine(root, "old-only-new");
        var oldOnlyResult = LegacyDataMigrator.MigrateIfNeeded(oldOnlyConfig, oldOnlyNewGame, oldOnlyRoot);
        var oldOnlyLibrary = JsonSerializer.Deserialize<InstanceLibrary>(File.ReadAllText(Path.Combine(oldOnlyConfig, "library.json")),
            new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } })!;
        Require(oldOnlyResult.KeptLegacyGameFolder && oldOnlyLibrary.Folders.Any(folder =>
                folder.Path == Path.Combine(oldOnlyRoot, "game") && folder.DisplayName == "旧版游戏目录（AppData）"),
            "legacy-without-library", "old-game-source", oldOnlyResult.KeptLegacyGameFolder, true);
    }

    private static async Task CheckJavaRuntimeAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        var settingsPath = Path.Combine(testRoot, "settings.json");
        await File.WriteAllTextAsync(settingsPath, "{\"unknown\":{\"keep\":true},\"download\":{\"fileNameFormat\":2}}");
        var settings = new SettingsStore(settingsPath);
        await settings.LoadAsync();
        Require(settings.Java.ListVersion == 0 && settings.Java.Entries.Count == 0, "java-settings", "missing-java-defaults", settings.Java.ListVersion, 0);
        settings.Java.Entries = [];
        await settings.SaveJavaAsync(settings.Java);
        var rawSettings = await File.ReadAllTextAsync(settingsPath);
        Require(rawSettings.Contains("\"unknown\"", StringComparison.Ordinal) && rawSettings.Contains("\"java\"", StringComparison.Ordinal),
            "java-settings", "unknown-key-preserved", rawSettings.Contains("\"unknown\"", StringComparison.Ordinal), true);
        var downloads = new DownloadSettingsStore(settings, settingsPath);
        await downloads.SaveAsync(new LauncherDownloadSettings { FileNameFormat = 3 });
        rawSettings = await File.ReadAllTextAsync(settingsPath);
        Require(rawSettings.Contains("\"java\"", StringComparison.Ordinal), "java-settings", "shared-store-java-preserved", rawSettings.Contains("\"java\"", StringComparison.Ordinal), true);

        var java8 = CreateJavaFixture(testRoot, "jdk-8", 8, false);
        var java17 = CreateJavaFixture(testRoot, "jdk-17", 17, false);
        var java21 = CreateJavaFixture(testRoot, "jdk-21", 21, false);
        var excluded = CreateJavaFixture(testRoot, Path.Combine("javapath", "jdk-99"), 99, false);
        var parser = new FixtureJavaParser([(java8, 8), (java17, 17), (java21, 21), (excluded, 99)]);
        var scanner = new FixtureJavaScanner([java8, java17, java17.ToUpperInvariant(), java21, excluded]);
        var manager = new JavaManager(settings, parser, [scanner]);
        var scan = await manager.ScanJavaAsync(force: true);
        Require(scan.Found == 3 && scan.Added == 3, "java-scan", "deduplicated-and-excluded", $"{scan.Found}/{scan.Added}", "3/3");
        Require(manager.Entries.All(entry => entry.Source == JavaSource.AutoScanned), "java-scan", "source", string.Join(',', manager.Entries.Select(entry => entry.Source)), JavaSource.AutoScanned);
        Require(manager.Entries.Select(entry => entry.Installation.MajorVersion).SequenceEqual([21, 17, 8]),
            "java-scan", "descending-list-order", string.Join(',', manager.Entries.Select(entry => entry.Installation.MajorVersion)), "21,17,8");

        await manager.SetSelectedAsync(java21);
        var selected21 = manager.Entries.Single(entry => entry.Installation.MajorVersion == 21);
        var rejectedDisable = false;
        try { await manager.SetEnabledAsync(selected21, false); }
        catch (InvalidOperationException) { rejectedDisable = true; }
        Require(rejectedDisable && selected21.IsEnabled, "java-manager", "selected-cannot-disable", rejectedDisable, true);

        var selector = new JavaSelector(manager);
        var automaticCandidate = selector.SelectAutomatic();
        Require(automaticCandidate?.Entry.Installation.MajorVersion == 8,
            "java-selector", "automatic-candidate-ignores-global-selection", automaticCandidate?.Entry.Installation.MajorVersion, 8);
        var strict = selector.Select(new Version(17, 0), new Version(17, int.MaxValue, int.MaxValue), null, null, true);
        Require(strict?.Entry.Installation.MajorVersion == 17, "java-selector", "strict-version-range", strict?.Entry.Installation.MajorVersion, 17);
        var preferred = selector.Select(new Version(17, 0), new Version(17, int.MaxValue, int.MaxValue), null, null, false);
        Require(preferred?.Entry.Installation.MajorVersion == 21, "java-selector", "non-strict-global-preference", preferred?.Entry.Installation.MajorVersion, 21);
        var disabledPreference = new InstanceSettings { JavaPreference = new JavaPreferenceExist(java8) };
        var fallback = selector.Select(new Version(17, 0), new Version(17, int.MaxValue, int.MaxValue), null, disabledPreference, true);
        Require(fallback?.Entry.Installation.MajorVersion == 17, "java-selector", "disabled-instance-fallback", fallback?.Entry.Installation.MajorVersion, 17);
        var outsideRelative = new InstanceSettings { JavaPreference = new JavaPreferenceRelative("..\\outside\\bin\\java.exe") };
        Require(selector.Select(null, null, null, outsideRelative, false)?.Entry.Installation.MajorVersion == 21,
            "java-selector", "relative-path-escape-fallback", selector.Select(null, null, null, outsideRelative, false)?.Entry.Installation.MajorVersion, 21);

        var duplicate = await manager.AddManualAsync(java17);
        Require(duplicate is not null && duplicate.Source == JavaSource.AutoScanned && manager.Entries.Count == 3,
            "java-add", "duplicate-path", manager.Entries.Count, 3);
        var manual = CreateJavaFixture(testRoot, "manual-jdk-11", 11, false);
        parser.Add(manual, 11);
        var addedManual = await manager.AddManualAsync(manual);
        Require(addedManual?.Source == JavaSource.ManualAdded && manager.Entries.Count == 4, "java-add", "manual-source", addedManual?.Source, JavaSource.ManualAdded);
        await manager.RemoveAsync(addedManual!);
        Require(manager.Entries.Count == 3 && File.Exists(manual), "java-remove", "does-not-delete-files", File.Exists(manual), true);

        var staleSettings = new SettingsStore(Path.Combine(testRoot, "stale-settings.json"));
        staleSettings.Java.Entries.Add(new JavaEntrySettings { Path = java8, Enabled = true, Source = JavaSource.ManualAdded });
        var staleManager = new JavaManager(staleSettings, parser, []);
        File.Delete(java8);
        staleManager.ReloadFromSettings();
        Require(staleManager.Entries.Count == 1 && !staleManager.Entries[0].Installation.IsStillAvailable,
            "java-stale-entry", "kept-as-unavailable", staleManager.Entries.Count, 1);

        Require(JavaInstallation.NormalizeVersion(new Version(1, 8, 0)) == new Version(8, 0, 0),
            "java-version", "legacy-normalization", JavaInstallation.NormalizeVersion(new Version(1, 8, 0)), new Version(8, 0, 0));
        Require(!JavaManager.ShouldEnableByDefault(new JavaInstallation(Path.GetDirectoryName(java21)!, new Version(11, 0), JavaBrand.Unknown, MachineArchitecture.X64, true, true)),
            "java-default-enabled", "new-jre-disabled", false, false);
    }

    private static async Task CheckAppearanceSettingsAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        var settingsPath = Path.Combine(testRoot, "settings.json");
        await File.WriteAllTextAsync(settingsPath, "{\"keepMe\":42}");
        var store = new SettingsStore(settingsPath);
        await store.LoadAsync();
        Require(store.Appearance.Theme == LauncherThemeMode.Light && store.Appearance.Material == SurfaceMaterial.Acrylic,
            "appearance-defaults", "theme-and-material", $"{store.Appearance.Theme}/{store.Appearance.Material}", "Light/Acrylic");

        var wallpaperPath = Path.Combine(testRoot, "sample.png");
        using (var sample = new SKBitmap(new SKImageInfo(96, 64, SKColorType.Bgra8888, SKAlphaType.Premul)))
        using (var canvas = new SKCanvas(sample))
        {
            canvas.Clear(new SKColor(0xF0, 0x8A, 0x24, 0xFF));
            using var encoded = sample.Encode(SKEncodedImageFormat.Png, 90);
            await File.WriteAllBytesAsync(wallpaperPath, encoded.ToArray());
        }

        await store.SaveAppearanceAsync(new AppearanceSettings
        {
            Theme = LauncherThemeMode.Dark,
            Material = SurfaceMaterial.Mica,
            ShowAmbientGlow = false,
            GlassOpacity = 9.5,
            BackgroundImagePath = $"  {wallpaperPath}  ",
            BackgroundBlurRadius = -12,
            BackgroundImageOpacity = 0.01
        });

        var reloaded = new SettingsStore(settingsPath);
        await reloaded.LoadAsync();
        Require(reloaded.Appearance.Theme == LauncherThemeMode.Dark && reloaded.Appearance.Material == SurfaceMaterial.Mica,
            "appearance-roundtrip", "theme-and-material", $"{reloaded.Appearance.Theme}/{reloaded.Appearance.Material}", "Dark/Mica");
        Require(!reloaded.Appearance.ShowAmbientGlow, "appearance-roundtrip", "ambient-glow", reloaded.Appearance.ShowAmbientGlow, false);
        Require(Math.Abs(reloaded.Appearance.GlassOpacity - AppearanceSettings.MaxGlassOpacity) < 0.001,
            "appearance-clamp", "glass-opacity", reloaded.Appearance.GlassOpacity, AppearanceSettings.MaxGlassOpacity);
        Require(Math.Abs(reloaded.Appearance.BackgroundBlurRadius - AppearanceSettings.MinBackgroundBlur) < 0.001,
            "appearance-clamp", "blur-radius", reloaded.Appearance.BackgroundBlurRadius, AppearanceSettings.MinBackgroundBlur);
        Require(Math.Abs(reloaded.Appearance.BackgroundImageOpacity - AppearanceSettings.MinBackgroundImageOpacity) < 0.001,
            "appearance-clamp", "bg-opacity", reloaded.Appearance.BackgroundImageOpacity, AppearanceSettings.MinBackgroundImageOpacity);
        Require(reloaded.Appearance.BackgroundImagePath == wallpaperPath,
            "appearance-trim", "bg-path", reloaded.Appearance.BackgroundImagePath, wallpaperPath);
        var raw = await File.ReadAllTextAsync(settingsPath);
        Require(raw.Contains("\"keepMe\"", StringComparison.Ordinal) && raw.Contains("\"appearance\"", StringComparison.Ordinal),
            "appearance-roundtrip", "unknown-preserved", raw.Contains("\"keepMe\"", StringComparison.Ordinal), true);

        var blurred = await BackdropImageService.LoadBlurredWallpaperAsync(wallpaperPath, 16);
        Require(blurred.Bitmap is { PixelWidth: 96, PixelHeight: 64 } && blurred.ErrorMessage is null,
            "appearance-wallpaper", "skia-blur", blurred.ErrorMessage ?? "ok", "ok");
        var missing = await BackdropImageService.LoadBlurredWallpaperAsync(Path.Combine(testRoot, "missing.png"), 12);
        Require(missing.Bitmap is null && !string.IsNullOrWhiteSpace(missing.ErrorMessage),
            "appearance-wallpaper", "missing-error", missing.ErrorMessage, "non-empty");
        var noise = BackdropImageService.GetNoiseTile();
        Require(noise is { PixelWidth: 128, PixelHeight: 128 }, "appearance-noise", "dimensions", $"{noise.PixelWidth}x{noise.PixelHeight}", "128x128");
        BackdropImageService.ClearCache();
    }

    private static string CreateJavaFixture(string root, string name, int major, bool jre)
    {
        var javaFolder = Path.Combine(root, name, "bin");
        Directory.CreateDirectory(javaFolder);
        var javaPath = Path.Combine(javaFolder, "java.exe");
        File.WriteAllBytes(javaPath, [0x4D, 0x5A]);
        if (!jre) File.WriteAllBytes(Path.Combine(javaFolder, "javac.exe"), [0x4D, 0x5A]);
        var lib = Path.Combine(root, name, "lib");
        Directory.CreateDirectory(lib);
        File.WriteAllBytes(Path.Combine(lib, jre ? "rt.jar" : "jvm.lib"), [1]);
        return javaPath;
    }

    private static async Task CheckLiveWebPAsync(string cacheDirectory)
    {
        using var service = new CommunityImageService(cacheDirectory);
        var image = await service.GetAsync(
            "https://cdn.modrinth.com/data/MPCX6s5C/b97fd5f7a893165052408b747286d6eb38d57abb_96.webp", 96);
        Require(image is { IsFrozen: true, PixelWidth: 96, PixelHeight: 96 },
            "live-webp", "decoded-image", image is null ? "<null>" : $"{image.PixelWidth}x{image.PixelHeight}, frozen={image.IsFrozen}", "96x96, frozen=true");
    }

    private static void Require(bool condition, string fixture, string property, object? actual, object? expected)
    {
        if (!condition) throw new InvalidOperationException($"{fixture}: {property}; actual={actual ?? "<null>"}; expected={expected ?? "<null>"}.");
    }

    private sealed class FixtureJavaParser(IEnumerable<(string Path, int Major)> fixtures) : IJavaParser
    {
        private readonly Dictionary<string, int> _fixtures = fixtures.ToDictionary(item => Path.GetFullPath(item.Path), item => item.Major, StringComparer.OrdinalIgnoreCase);
        public void Add(string path, int major) => _fixtures[Path.GetFullPath(path)] = major;
        public JavaInstallation? Parse(string javaExePath)
        {
            var fullPath = Path.GetFullPath(javaExePath);
            if (!File.Exists(fullPath) || !_fixtures.TryGetValue(fullPath, out var major)) return null;
            return new JavaInstallation(Path.GetDirectoryName(fullPath)!, new Version(major, 0, 0), JavaBrand.EclipseTemurin,
                MachineArchitecture.X64, true, !File.Exists(Path.Combine(Path.GetDirectoryName(fullPath)!, "javac.exe")));
        }
    }

    private sealed class FixtureJavaScanner(IReadOnlyList<string> paths) : IJavaScanner
    {
        public Task<IReadOnlyList<string>> ScanAsync(CancellationToken cancellationToken = default) => Task.FromResult(paths);
    }

    private sealed class FakeImageHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public AuthenticationHeaderValue? LastAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastAuthorization = request.Headers.Authorization;
            return Task.FromResult(response(request));
        }
    }

    private sealed class FakeForgeInstallHandler(byte[] installer, string libraryPath, byte[] library) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var bytes = request.RequestUri?.AbsolutePath.EndsWith("forge-installer.jar", StringComparison.OrdinalIgnoreCase) == true
                ? installer
                : request.RequestUri?.AbsolutePath.EndsWith(libraryPath, StringComparison.OrdinalIgnoreCase) == true
                    ? library
                    : throw new InvalidOperationException($"Unexpected Forge installer request: {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    private sealed class FakeModernForgeInstallHandler(byte[] installer, byte[] minecraftJson, byte[] mappings) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var bytes = path.EndsWith("forge-installer.jar", StringComparison.OrdinalIgnoreCase) ? installer
                : path.EndsWith("1.20.1.json", StringComparison.OrdinalIgnoreCase) ? minecraftJson
                : path.EndsWith("mappings.txt", StringComparison.OrdinalIgnoreCase) ? mappings
                : throw new InvalidOperationException($"Unexpected modern Forge request: {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }

    private sealed class FakeCurseForgeRangeHandler(byte[] content, bool supportsRanges) : HttpMessageHandler
    {
        private int _activeRangeRequests;
        private int _maximumConcurrentRangeRequests;
        private int _rangeRequestCount;
        private int _sequentialRequestCount;
        private int _authenticatedRequestCount;

        public ConcurrentQueue<string> RequestHosts { get; } = new();
        public int RangeRequestCount => Volatile.Read(ref _rangeRequestCount);
        public int SequentialRequestCount => Volatile.Read(ref _sequentialRequestCount);
        public int AuthenticatedRequestCount => Volatile.Read(ref _authenticatedRequestCount);
        public int MaximumConcurrentRangeRequests => Volatile.Read(ref _maximumConcurrentRangeRequests);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestHosts.Enqueue(request.RequestUri!.Host);
            if (request.Headers.Contains("x-api-key")) Interlocked.Increment(ref _authenticatedRequestCount);
            var range = request.Headers.Range?.Ranges.SingleOrDefault();
            if (range is null)
            {
                Interlocked.Increment(ref _sequentialRequestCount);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            }

            Interlocked.Increment(ref _rangeRequestCount);
            if (!supportsRanges)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

            var start = range.From ?? throw new InvalidOperationException("Range start is missing.");
            var end = range.To ?? throw new InvalidOperationException("Range end is missing.");
            var active = Interlocked.Increment(ref _activeRangeRequests);
            UpdateMaximum(active);
            try
            {
                await Task.Delay(25, cancellationToken);
                var bytes = new byte[checked((int)(end - start + 1))];
                Array.Copy(content, checked((int)start), bytes, 0, bytes.Length);
                var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
                {
                    Content = new ByteArrayContent(bytes)
                };
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, content.LongLength);
                return response;
            }
            finally
            {
                Interlocked.Decrement(ref _activeRangeRequests);
            }
        }

        private void UpdateMaximum(int active)
        {
            while (true)
            {
                var current = Volatile.Read(ref _maximumConcurrentRangeRequests);
                if (active <= current || Interlocked.CompareExchange(ref _maximumConcurrentRangeRequests, active, current) == current)
                    return;
            }
        }
    }

    private sealed class FakeSlowThenFastFileHandler(byte[] content) : HttpMessageHandler
    {
        private int _resumeRequestCount;

        public ConcurrentQueue<string> RequestHosts { get; } = new();
        public int ResumeRequestCount => Volatile.Read(ref _resumeRequestCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;
            RequestHosts.Enqueue(host);
            if (host == "edge.forgecdn.net")
            {
                var slowContent = new StreamContent(new SlowReadStream(content, 32 * 1024, TimeSpan.FromSeconds(1)));
                slowContent.Headers.ContentLength = content.LongLength;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = slowContent });
            }

            var range = request.Headers.Range?.Ranges.SingleOrDefault();
            if (range is { From: { } start })
            {
                Interlocked.Increment(ref _resumeRequestCount);
                var end = range.To ?? content.LongLength - 1;
                var bytes = new byte[checked((int)(end - start + 1))];
                Array.Copy(content, checked((int)start), bytes, 0, bytes.Length);
                var partial = new HttpResponseMessage(HttpStatusCode.PartialContent)
                {
                    Content = new ByteArrayContent(bytes)
                };
                partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, content.LongLength);
                return Task.FromResult(partial);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(content)
            });
        }
    }

    private static async Task CheckVsCodeLocatorAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        static void WriteFakePe(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = new byte[128];
            bytes[0] = (byte)'M';
            bytes[1] = (byte)'Z';
            File.WriteAllBytes(path, bytes);
        }

        // 1) Parsing helpers for DisplayIcon and protocol open commands
        var iconPath = VsCodeLocator.CleanDisplayIconPath(@"D:\Microsoft VS Code\Code.exe,0");
        Require(iconPath == @"D:\Microsoft VS Code\Code.exe", "vscode-icon-clean", "unquoted", iconPath, @"D:\Microsoft VS Code\Code.exe");
        var quotedIcon = VsCodeLocator.CleanDisplayIconPath("\"D:\\Microsoft VS Code\\Code.exe\",0");
        Require(quotedIcon == @"D:\Microsoft VS Code\Code.exe", "vscode-icon-clean", "quoted", quotedIcon, @"D:\Microsoft VS Code\Code.exe");
        var cmdExe = VsCodeLocator.ExtractCommandExecutable("\"D:\\Microsoft VS Code\\Code.exe\" --open-url -- \"%1\"");
        Require(cmdExe == @"D:\Microsoft VS Code\Code.exe", "vscode-cmd-extract", "quoted", cmdExe, @"D:\Microsoft VS Code\Code.exe");

        // 2) bin\code.cmd and bin\code resolve to parent ..\Code.exe
        var stableDir = Path.Combine(testRoot, "Microsoft VS Code");
        var stableBin = Path.Combine(stableDir, "bin");
        var stableExe = Path.Combine(stableDir, "Code.exe");
        var stableCmd = Path.Combine(stableBin, "code.cmd");
        var stableShim = Path.Combine(stableBin, "code");
        WriteFakePe(stableExe);
        Directory.CreateDirectory(stableBin);
        File.WriteAllText(stableCmd, "@echo off");
        File.WriteAllText(stableShim, "#!/bin/sh");

        var fromCmd = VsCodeLocator.ResolveFromCandidatePath(stableCmd, allowArbitraryExe: false);
        Require(fromCmd is not null && string.Equals(fromCmd.Value.Path, stableExe, StringComparison.OrdinalIgnoreCase) && !fromCmd.Value.IsCommandScript,
            "vscode-resolve-cmd", "parent-exe", fromCmd?.Path, stableExe);
        var fromShim = VsCodeLocator.ResolveFromCandidatePath(stableShim, allowArbitraryExe: false);
        Require(fromShim is not null && string.Equals(fromShim.Value.Path, stableExe, StringComparison.OrdinalIgnoreCase) && !fromShim.Value.IsCommandScript,
            "vscode-resolve-shim", "parent-exe", fromShim?.Path, stableExe);

        // 3) Fallback to code.cmd when Code.exe is absent
        var cmdOnlyDir = Path.Combine(testRoot, "cmd-only", "bin");
        var cmdOnly = Path.Combine(cmdOnlyDir, "code.cmd");
        Directory.CreateDirectory(cmdOnlyDir);
        File.WriteAllText(cmdOnly, "@echo off");
        var fromCmdOnly = VsCodeLocator.ResolveFromCandidatePath(cmdOnly, allowArbitraryExe: false);
        Require(fromCmdOnly is not null && string.Equals(fromCmdOnly.Value.Path, cmdOnly, StringComparison.OrdinalIgnoreCase) && fromCmdOnly.Value.IsCommandScript,
            "vscode-resolve-cmd-only", "script", fromCmdOnly?.ToString(), cmdOnly);

        // 4) Non-PE fake Code.exe is rejected
        var brokenExe = Path.Combine(testRoot, "broken", "Code.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(brokenExe)!);
        File.WriteAllText(brokenExe, "not a pe binary");
        Require(VsCodeLocator.ResolveFromCandidatePath(brokenExe, allowArbitraryExe: false) is null,
            "vscode-invalid-pe", "auto", "not-null", "null");
        var (brokenManual, brokenReason) = VsCodeLocator.ValidateManualPath(brokenExe);
        Require(brokenManual is null && !string.IsNullOrWhiteSpace(brokenReason),
            "vscode-invalid-pe", "manual", brokenReason, "non-empty reason");

        // 5) Deduplication and ranking: Stable .exe > Stable .cmd > Insiders .exe
        var insidersExe = Path.Combine(testRoot, "Microsoft VS Code Insiders", "Code - Insiders.exe");
        WriteFakePe(insidersExe);
        var ranked = VsCodeLocator.DeduplicateAndRank(
        [
            (insidersExe, VsCodeDetectionSource.RegistryAppPaths),
            (cmdOnly, VsCodeDetectionSource.PathEnvironment),
            (stableExe, VsCodeDetectionSource.FixedDriveScan),
            (stableCmd, VsCodeDetectionSource.RegistryUninstall)
        ]);
        Require(ranked.Count == 3, "vscode-rank", "count", ranked.Count.ToString(), "3");
        Require(string.Equals(ranked[0].ExecutablePath, stableExe, StringComparison.OrdinalIgnoreCase)
            && ranked[0].Source == VsCodeDetectionSource.RegistryUninstall,
            "vscode-rank", "first", $"{ranked[0].ExecutablePath} ({ranked[0].Source})", $"{stableExe} (RegistryUninstall)");
        Require(ranked[1].IsCommandScript && !ranked[1].IsInsiders, "vscode-rank", "second", ranked[1].ToString(), "stable cmd");
        Require(ranked[2].IsInsiders, "vscode-rank", "third", ranked[2].ToString(), "insiders exe");

        // 6) SettingsStore additive persistence + force auto-detect clearing invalid manual path
        var settingsPath = Path.Combine(testRoot, "settings.json");
        var store = new SettingsStore(settingsPath);
        await store.LoadAsync();
        var rawBefore = await File.ReadAllTextAsync(settingsPath);
        Require(!rawBefore.Contains("\"tools\"", StringComparison.OrdinalIgnoreCase),
            "vscode-settings", "additive-omit", rawBefore, "no tools block by default");

        var locator = new VsCodeLocator(store, _ => Task.FromResult<IReadOnlyList<(string, VsCodeDetectionSource)>>(
        [
            (insidersExe, VsCodeDetectionSource.DefaultDirectory),
            (stableCmd, VsCodeDetectionSource.PathEnvironment)
        ]));

        var firstDetect = await locator.DetectAsync(force: true);
        Require(firstDetect.State.Active is not null && string.Equals(firstDetect.State.Active.ExecutablePath, stableExe, StringComparison.OrdinalIgnoreCase),
            "vscode-detect", "active", firstDetect.State.Active?.ExecutablePath, stableExe);
        Require(firstDetect.State.Candidates.Count == 2, "vscode-detect", "candidates", firstDetect.State.Candidates.Count.ToString(), "2");

        // Manual override persists across reload and stays intact during force detect when valid
        await locator.SetManualPathAsync(insidersExe);
        var reloaded = new SettingsStore(settingsPath);
        await reloaded.LoadAsync();
        Require(string.Equals(reloaded.Tools.VsCodePath, insidersExe, StringComparison.OrdinalIgnoreCase),
            "vscode-settings", "manual-roundtrip", reloaded.Tools.VsCodePath, insidersExe);

        var keepValidManual = await locator.DetectAsync(force: true);
        Require(!keepValidManual.ClearedInvalidManualPath
            && keepValidManual.State.HasManualOverride
            && string.Equals(keepValidManual.State.Active?.ExecutablePath, insidersExe, StringComparison.OrdinalIgnoreCase),
            "vscode-detect", "preserve-valid-manual", keepValidManual.State.Active?.ExecutablePath, insidersExe);

        // Broken manual path yields Active=null on reload, then force detect clears it and restores auto-detected stable
        await store.SaveToolsAsync(new ToolSettings { VsCodePath = Path.Combine(testRoot, "missing", "Code.exe") });
        locator.ReloadManualFromSettings();
        var invalidSnapshot = locator.GetSnapshot();
        Require(!invalidSnapshot.IsAvailable && !string.IsNullOrWhiteSpace(invalidSnapshot.InvalidManualReason),
            "vscode-invalid-manual", "snapshot", invalidSnapshot.InvalidManualReason, "invalid reason");

        var recovered = await locator.DetectAsync(force: true);
        Require(recovered.ClearedInvalidManualPath
            && !recovered.State.HasManualOverride
            && string.Equals(recovered.State.Active?.ExecutablePath, stableExe, StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(store.Tools.VsCodePath),
            "vscode-invalid-manual", "recover", recovered.State.Active?.ExecutablePath, stableExe);
    }

    private static async Task CheckGameInstallAssetsAndRulesAsync(string testRoot)
    {
        var gameRoot = Path.Combine(testRoot, "game");
        Directory.CreateDirectory(gameRoot);
        var clientBytes = "vanilla client jar"u8.ToArray();
        var clientHash = Convert.ToHexString(SHA1.HashData(clientBytes)).ToLowerInvariant();
        var winLibBytes = "windows library"u8.ToArray();
        var winLibHash = Convert.ToHexString(SHA1.HashData(winLibBytes)).ToLowerInvariant();
        var nativeBytes = "windows native"u8.ToArray();
        var nativeHash = Convert.ToHexString(SHA1.HashData(nativeBytes)).ToLowerInvariant();
        var assetABytes = "asset a"u8.ToArray();
        var assetAHash = Convert.ToHexString(SHA1.HashData(assetABytes)).ToLowerInvariant();
        var assetBBytes = "asset b"u8.ToArray();
        var assetBHash = Convert.ToHexString(SHA1.HashData(assetBBytes)).ToLowerInvariant();

        var assetIndexBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            objects = new Dictionary<string, object>
            {
                ["a.ogg"] = new { hash = assetAHash, size = assetABytes.Length },
                ["a-dup.ogg"] = new { hash = assetAHash, size = assetABytes.Length },
                ["b.ogg"] = new { hash = assetBHash, size = assetBBytes.Length }
            }
        });
        var assetIndexHash = Convert.ToHexString(SHA1.HashData(assetIndexBytes)).ToLowerInvariant();

        var versionJsonBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            id = "1.20.1",
            javaVersion = new { majorVersion = 17 },
            downloads = new
            {
                client = new { url = "https://example.invalid/client.jar", sha1 = clientHash, size = clientBytes.Length }
            },
            assetIndex = new { id = "5", url = "https://example.invalid/assets-5.json", sha1 = assetIndexHash, size = assetIndexBytes.Length },
            libraries = new object[]
            {
                new
                {
                    name = "org.example:win-only:1.0",
                    rules = new object[] { new { action = "allow", os = new { name = "windows" } } },
                    downloads = new
                    {
                        artifact = new { path = "org/example/win-only/1.0/win-only-1.0.jar", url = "https://example.invalid/win-only.jar", sha1 = winLibHash, size = winLibBytes.Length },
                        classifiers = new Dictionary<string, object>
                        {
                            ["natives-windows"] = new { path = "org/example/win-only/1.0/win-only-1.0-natives-windows.jar", url = "https://example.invalid/win-native.jar", sha1 = nativeHash, size = nativeBytes.Length }
                        }
                    },
                    natives = new Dictionary<string, string> { ["windows"] = "natives-windows" }
                },
                new
                {
                    name = "org.example:osx-only:1.0",
                    rules = new object[] { new { action = "allow", os = new { name = "osx" } } },
                    downloads = new
                    {
                        artifact = new { path = "org/example/osx-only/1.0/osx-only-1.0.jar", url = "https://example.invalid/osx-only.jar", sha1 = winLibHash, size = winLibBytes.Length }
                    }
                }
            }
        });
        var versionJsonHash = Convert.ToHexString(SHA1.HashData(versionJsonBytes)).ToLowerInvariant();

        var handler = new FakeRouteHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? string.Empty;
            if (path.EndsWith("/version.json", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(versionJsonBytes);
            if (path.EndsWith("/client.jar", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(clientBytes);
            if (path.EndsWith("/win-only.jar", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(winLibBytes);
            if (path.EndsWith("/win-native.jar", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(nativeBytes);
            if (path.EndsWith("/osx-only.jar", StringComparison.Ordinal))
                throw new InvalidOperationException("Non-Windows library should be skipped by OS rules.");
            if (path.EndsWith("/assets-5.json", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(assetIndexBytes);
            if (path.EndsWith($"/{assetAHash}", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(assetABytes);
            if (path.EndsWith($"/{assetBHash}", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(assetBBytes);
            throw new InvalidOperationException($"Unexpected game install request: {req.RequestUri}");
        });

        using var transport = new DownloadTransport(handler, Path.Combine(testRoot, "download.log"));
        var settings = new DownloadSettingsStore(Path.Combine(testRoot, "settings.json"));
        await settings.LoadAsync();
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);

        // Configure a JavaManager with ONLY Java 21 (no Java 17): vanilla download must still succeed.
        var java21 = CreateJavaFixture(testRoot, "jdk-21", 21, false);
        var javaSettings = new SettingsStore(Path.Combine(testRoot, "java-settings.json"));
        await javaSettings.LoadAsync();
        var javaManager = new JavaManager(javaSettings, new FixtureJavaParser([(java21, 21)]), [new FixtureJavaScanner([java21])]);
        await javaManager.ScanJavaAsync(force: true);
        var selector = new JavaSelector(javaManager);

        var versions = new VersionCatalog(transport, settings, Path.Combine(testRoot, "cache"));
        var games = new GameInstallService(versions, transport, settings, catalog, new DownloadQueue(), selector);
        var entry = new MinecraftVersionEntry("1.20.1", "release", DateTimeOffset.UtcNow, new Uri("https://example.invalid/version.json"), versionJsonHash, false);
        var result = await games.InstallAsync(new GameInstallRequest(gameRoot, entry, "1.20.1"));

        var clientExists = File.Exists(Path.Combine(result.Directory, "1.20.1.jar"));
        var winLibExists = File.Exists(Path.Combine(gameRoot, "libraries", "org", "example", "win-only", "1.0", "win-only-1.0.jar"));
        var winNativeExists = File.Exists(Path.Combine(gameRoot, "libraries", "org", "example", "win-only", "1.0", "win-only-1.0-natives-windows.jar"));
        var osxSkipped = !File.Exists(Path.Combine(gameRoot, "libraries", "org", "example", "osx-only", "1.0", "osx-only-1.0.jar"));
        var assetAMatch = File.ReadAllBytes(Path.Combine(gameRoot, "assets", "objects", assetAHash[..2], assetAHash)).SequenceEqual(assetABytes);
        var assetBMatch = File.ReadAllBytes(Path.Combine(gameRoot, "assets", "objects", assetBHash[..2], assetBHash)).SequenceEqual(assetBBytes);
        Require(clientExists, "game-install-no-java17", "client-jar", clientExists, true);
        Require(winLibExists, "game-install-rules", "win-lib", winLibExists, true);
        Require(winNativeExists, "game-install-rules", "win-native", winNativeExists, true);
        Require(osxSkipped, "game-install-rules", "osx-skipped", osxSkipped, true);
        Require(assetAMatch, "game-install-assets", "asset-a", assetAMatch, true);
        Require(assetBMatch, "game-install-assets", "asset-b", assetBMatch, true);
    }

    private static async Task CheckOptiFineClassAndInstallAsync(string testRoot)
    {
        Require(LoaderInstallService.GetOptiFineCompatibilityError("1.21.1", "NeoForge") is not null, "optifine-compat", "neoforge", "blocked", "blocked");
        Require(LoaderInstallService.GetOptiFineCompatibilityError("1.14.2", "Forge") is not null, "optifine-compat", "forge-1.14.2", "blocked", "blocked");
        Require(LoaderInstallService.GetOptiFineCompatibilityError("1.20.5", "Fabric") is not null, "optifine-compat", "fabric-1.20.5", "blocked", "blocked");
        Require(LoaderInstallService.GetOptiFineCompatibilityError("1.20.1", "Forge") is null, "optifine-compat", "forge-1.20.1", null, null);

        var classBytes = CreateMinimalOptiFineConfigClass("1.20.1", "HD_U", "I6");
        var parsed = LoaderInstallService.ParseOptiFineConfigClass(classBytes);
        Require(parsed["MC_VERSION"] == "1.20.1" && parsed["OF_EDITION"] == "HD_U" && parsed["OF_RELEASE"] == "I6",
            "optifine-class-parse", "constants", $"{parsed.GetValueOrDefault("MC_VERSION")}/{parsed.GetValueOrDefault("OF_EDITION")}/{parsed.GetValueOrDefault("OF_RELEASE")}", "1.20.1/HD_U/I6");

        var gameRoot = Path.Combine(testRoot, "game");
        var baseDir = Path.Combine(gameRoot, "versions", "1.20.1");
        Directory.CreateDirectory(baseDir);
        await File.WriteAllTextAsync(Path.Combine(baseDir, "1.20.1.json"), "{\"id\":\"1.20.1\",\"type\":\"release\"}");
        await File.WriteAllBytesAsync(Path.Combine(baseDir, "1.20.1.jar"), "base jar"u8.ToArray());

        var lwBytes = "fake launchwrapper 2.0"u8.ToArray();
        var validInstaller = CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["net/optifine/Config.class"] = classBytes,
            ["launchwrapper-2.0.jar"] = lwBytes
        });
        var mismatchedInstaller = CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["net/optifine/Config.class"] = CreateMinimalOptiFineConfigClass("1.19.2", "HD_U", "I2")
        });

        var handler = new FakeRouteHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? string.Empty;
            if (path.EndsWith("/1.20.1/HD_U/I6", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(validInstaller);
            if (path.EndsWith("/1.20.1/HD_U/BAD", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(mismatchedInstaller);
            throw new InvalidOperationException($"Unexpected OptiFine request: {req.RequestUri}");
        });

        using var transport = new DownloadTransport(handler, Path.Combine(testRoot, "download.log"));
        var settings = new DownloadSettingsStore(Path.Combine(testRoot, "settings.json"));
        await settings.LoadAsync();
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);
        var versions = new VersionCatalog(transport, settings, Path.Combine(testRoot, "cache"));
        var queue = new DownloadQueue();
        var games = new GameInstallService(versions, transport, settings, catalog, queue);
        var loaderService = new LoaderInstallService(versions, transport, settings, games, catalog, queue);
        var mc = new MinecraftVersionEntry("1.20.1", "release", DateTimeOffset.UtcNow, new Uri("https://example.invalid/1.20.1.json"), null, false);

        // 1) Mismatched Config.class fails and leaves no version directory.
        var rejected = false;
        try
        {
            await loaderService.InstallAsync(new LoaderInstallRequest(gameRoot, mc,
                new LoaderVersionEntry("OptiFine", "HD_U BAD", true, "1.20.1", InstallerUri: "https://example.invalid/optifine/1.20.1/HD_U/BAD"),
                "1.20.1 OptiFine Bad"));
        }
        catch (InvalidDataException) { rejected = true; }
        Require(rejected && !Directory.Exists(Path.Combine(gameRoot, "versions", "1.20.1 OptiFine Bad")),
            "optifine-mismatch", "rejected-and-cleaned", rejected, true);

        // 2) Valid OptiFine installs cleanly and is recognized by VersionMetadataParser.
        var result = await loaderService.InstallAsync(new LoaderInstallRequest(gameRoot, mc,
            new LoaderVersionEntry("OptiFine", "HD_U I6", true, "1.20.1", InstallerUri: "https://example.invalid/optifine/1.20.1/HD_U/I6"),
            "1.20.1 OptiFine"));
        var meta = VersionMetadataParser.Parse(result.Directory, "1.20.1 OptiFine");
        Require(meta.OptiFineVersion == "1.20.1_HD_U_I6" && meta.MinecraftVersion == "1.20.1",
            "optifine-install", "parsed-metadata", $"{meta.MinecraftVersion}/{meta.OptiFineVersion}", "1.20.1/1.20.1_HD_U_I6");
        Require(File.ReadAllBytes(Path.Combine(gameRoot, "libraries", "optifine", "launchwrapper", "2.0", "launchwrapper-2.0.jar")).SequenceEqual(lwBytes),
            "optifine-install", "launchwrapper-extracted", true, true);
    }

    private static async Task CheckModpackWithLoaderAndCurseForgeAsync(string testRoot)
    {
        var gameRoot = Path.Combine(testRoot, "game");
        var baseDir = Path.Combine(gameRoot, "versions", "1.20.1");
        Directory.CreateDirectory(baseDir);
        await File.WriteAllTextAsync(Path.Combine(baseDir, "1.20.1.json"), "{\"id\":\"1.20.1\",\"type\":\"release\"}");
        await File.WriteAllBytesAsync(Path.Combine(baseDir, "1.20.1.jar"), "base jar"u8.ToArray());

        var fabricLibBytes = "fabric loader jar"u8.ToArray();
        var fabricLibHash = Convert.ToHexString(SHA1.HashData(fabricLibBytes)).ToLowerInvariant();
        var fabricProfileBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            id = "fabric-loader-0.15.11-1.20.1",
            inheritsFrom = "1.20.1",
            mainClass = "net.fabricmc.loader.impl.launch.knot.KnotClient",
            libraries = new[]
            {
                new { name = "net.fabricmc:fabric-loader:0.15.11", url = "https://maven.fabricmc.net/", sha1 = fabricLibHash, size = fabricLibBytes.Length }
            }
        });

        var clientModBytes = "client mod jar"u8.ToArray();
        var clientModSha1 = Convert.ToHexString(SHA1.HashData(clientModBytes)).ToLowerInvariant();
        var clientModMd5 = Convert.ToHexString(MD5.HashData(clientModBytes)).ToLowerInvariant();
        var packBytes = "resourcepack zip"u8.ToArray();
        var packSha1 = Convert.ToHexString(SHA1.HashData(packBytes)).ToLowerInvariant();

        var mrpackPath = Path.Combine(testRoot, "sample.mrpack");
        await File.WriteAllBytesAsync(mrpackPath, CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["modrinth.index.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                formatVersion = 1,
                name = "Fabric Pack",
                dependencies = new Dictionary<string, string>
                {
                    ["minecraft"] = "1.20.1",
                    ["fabric-loader"] = "0.15.11"
                },
                files = new object[]
                {
                    new
                    {
                        path = "mods/client-mod.jar",
                        downloads = new[] { "https://example.invalid/files/client-mod.jar" },
                        hashes = new Dictionary<string, string> { ["sha1"] = clientModSha1 },
                        fileSize = clientModBytes.Length
                    },
                    new
                    {
                        path = "mods/server-only.jar",
                        env = new Dictionary<string, string> { ["client"] = "unsupported", ["server"] = "required" },
                        downloads = new[] { "https://example.invalid/files/server-only.jar" },
                        hashes = new Dictionary<string, string> { ["sha1"] = clientModSha1 },
                        fileSize = clientModBytes.Length
                    }
                }
            }),
            ["overrides/config/sample.txt"] = "hello override"u8.ToArray()
        }));

        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            id = "1.20.1",
            downloads = new { client = new { url = "https://example.invalid/1.20.1.jar", sha1 = clientModSha1, size = 8 } }
        });
        var versionsCatalogJson = JsonSerializer.SerializeToUtf8Bytes(new
        {
            versions = new[] { new { id = "1.20.1", type = "release", url = "https://example.invalid/1.20.1.json", releaseTime = "2023-06-12T00:00:00Z" } }
        });

        var transportHandler = new FakeRouteHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? string.Empty;
            if (path.EndsWith("version_manifest.json", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(versionsCatalogJson);
            if (path.EndsWith("/1.20.1.json", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(manifestBytes);
            if (path.EndsWith("/versions/loader/1.20.1", StringComparison.Ordinal))
                return FakeRouteHandler.Bytes(JsonSerializer.SerializeToUtf8Bytes(new[] { new { loader = new { version = "0.15.11", stable = true } } }));
            if (path.EndsWith("/versions/loader/1.20.1/0.15.11/profile/json", StringComparison.Ordinal))
                return FakeRouteHandler.Bytes(fabricProfileBytes);
            if (path.EndsWith("/fabric-loader-0.15.11.jar", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(fabricLibBytes);
            if (path.EndsWith("/files/client-mod.jar", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(clientModBytes);
            if (path.EndsWith("/files/server-only.jar", StringComparison.Ordinal))
                throw new InvalidOperationException("Server-only mod should be skipped on client.");
            if (path.EndsWith("/files/pack.zip", StringComparison.Ordinal)) return FakeRouteHandler.Bytes(packBytes);
            throw new InvalidOperationException($"Unexpected modpack transport request: {req.RequestUri}");
        });

        var cfHandler = new FakeRouteHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? string.Empty;
            if (path.EndsWith("/mods/files", StringComparison.Ordinal))
            {
                return FakeRouteHandler.Bytes(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    data = new object[]
                    {
                        new
                        {
                            id = 2001, modId = 1001, fileName = "cf-mod.jar",
                            downloadUrl = "https://example.invalid/files/client-mod.jar",
                            fileLength = clientModBytes.Length,
                            hashes = new[] { new { value = clientModMd5, algo = 2 } }
                        },
                        new
                        {
                            id = 2002, modId = 1002, fileName = "cf-pack.zip",
                            downloadUrl = "https://example.invalid/files/pack.zip",
                            fileLength = packBytes.Length,
                            hashes = new[] { new { value = packSha1, algo = 1 } }
                        },
                        new
                        {
                            id = 2003, modId = 1003, fileName = "blocked-mod.jar",
                            downloadUrl = (string?)null,
                            fileLength = 10,
                            hashes = new[] { new { value = packSha1, algo = 1 } }
                        }
                    }
                }));
            }
            if (path.EndsWith("/mods", StringComparison.Ordinal))
            {
                return FakeRouteHandler.Bytes(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    data = new[]
                    {
                        new { id = 1001, classId = 6 },
                        new { id = 1002, classId = 12 }
                    }
                }));
            }
            throw new InvalidOperationException($"Unexpected CurseForge request: {req.RequestUri}");
        });

        using var transport = new DownloadTransport(transportHandler, Path.Combine(testRoot, "download.log"));
        var settings = new DownloadSettingsStore(Path.Combine(testRoot, "settings.json"));
        await settings.LoadAsync();
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);
        var versions = new VersionCatalog(transport, settings, Path.Combine(testRoot, "cache"));
        var queue = new DownloadQueue();
        var games = new GameInstallService(versions, transport, settings, catalog, queue);
        var loaders = new LoaderInstallService(versions, transport, settings, games, catalog, queue);
        var cfCatalog = new CurseForgeCatalog(settings, cfHandler);
        var modpackInstaller = new ModpackInstaller(versions, games, catalog, transport, settings, loaders, cfCatalog);

        // 1) Modrinth pack with Fabric loader installs atomically with Fabric + mods + overrides + modpack metadata.
        var mrResult = await modpackInstaller.InstallAsync(new ModpackInstallRequest(gameRoot, mrpackPath, "Fabric Pack"));
        var scanned = (await catalog.RefreshAsync()).Single(i => string.Equals(i.Path, mrResult.Directory, StringComparison.OrdinalIgnoreCase));
        Require(scanned.Loader == "Fabric" && scanned.LoaderVersion == "0.15.11" && scanned.InstallKind == "modpack",
            "modpack-fabric", "scanned-loader-and-kind", $"{scanned.Loader} {scanned.LoaderVersion}/{scanned.InstallKind}", "Fabric 0.15.11/modpack");
        Require(File.Exists(Path.Combine(mrResult.Directory, "mods", "client-mod.jar")), "modpack-fabric", "client-mod", true, true);
        Require(!File.Exists(Path.Combine(mrResult.Directory, "mods", "server-only.jar")), "modpack-fabric", "server-mod-skipped", true, true);
        Require(File.Exists(Path.Combine(mrResult.Directory, "config", "sample.txt")), "modpack-fabric", "override", true, true);

        // 2) CurseForge manifest with projectID/fileID resolves URLs, MD5 algo=2, and classId folders.
        var cfZipPath = Path.Combine(testRoot, "cf-pack.zip");
        await File.WriteAllBytesAsync(cfZipPath, CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                name = "CF Pack",
                minecraft = new { version = "1.20.1", modLoaders = new[] { new { id = "fabric-0.15.11", primary = true } } },
                files = new[]
                {
                    new { projectID = 1001, fileID = 2001, required = true },
                    new { projectID = 1002, fileID = 2002, required = true }
                }
            })
        }));
        var cfResult = await modpackInstaller.InstallAsync(new ModpackInstallRequest(gameRoot, cfZipPath, "CF Pack"));
        Require(File.Exists(Path.Combine(cfResult.Directory, "mods", "cf-mod.jar")), "modpack-curseforge", "md5-mod", true, true);
        Require(File.Exists(Path.Combine(cfResult.Directory, "resourcepacks", "cf-pack.zip")), "modpack-curseforge", "classid-resourcepack", true, true);

        // 3) CurseForge blocked downloadUrl fails honestly without creating instance.
        var blockedZipPath = Path.Combine(testRoot, "cf-blocked.zip");
        await File.WriteAllBytesAsync(blockedZipPath, CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                name = "CF Blocked",
                minecraft = new { version = "1.20.1", modLoaders = new[] { new { id = "fabric-0.15.11", primary = true } } },
                files = new[] { new { projectID = 1003, fileID = 2003, required = true } }
            })
        }));
        var blockedFailed = false;
        try { await modpackInstaller.InstallAsync(new ModpackInstallRequest(gameRoot, blockedZipPath, "CF Blocked")); }
        catch (InvalidDataException) { blockedFailed = true; }
        Require(blockedFailed && !Directory.Exists(Path.Combine(gameRoot, "versions", "CF Blocked")),
            "modpack-curseforge-blocked", "fails-cleanly", blockedFailed, true);
    }

    private static byte[] CreateZipBytes(IReadOnlyDictionary<string, byte[]> entries)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            foreach (var (path, bytes) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }
        return memory.ToArray();
    }

    private static byte[] CreateMinimalOptiFineConfigClass(string mcVersion, string edition, string release)
    {
        // Minimal JVM class file with UTF8 constant pool entries for MC_VERSION, OF_EDITION, OF_RELEASE.
        static void WriteU2(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)(v & 0xFF)); }
        static void WriteUtf8(Stream s, string value)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(value);
            s.WriteByte(1); // CONSTANT_Utf8
            WriteU2(s, (ushort)bytes.Length);
            s.Write(bytes, 0, bytes.Length);
        }
        using var ms = new MemoryStream();
        ms.Write([0xCA, 0xFE, 0xBA, 0xBE]); // magic
        WriteU2(ms, 0); // minor
        WriteU2(ms, 52); // major (Java 8)
        WriteU2(ms, 7); // cp_count = 6 entries + 1
        WriteUtf8(ms, "MC_VERSION");
        WriteUtf8(ms, mcVersion);
        WriteUtf8(ms, "OF_EDITION");
        WriteUtf8(ms, edition);
        WriteUtf8(ms, "OF_RELEASE");
        WriteUtf8(ms, release);
        return ms.ToArray();
    }

    private sealed class FakeRouteHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));

        public static HttpResponseMessage Bytes(byte[] content) =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
    }

    private sealed class SlowReadStream(byte[] content, int maxRead, TimeSpan delay) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(delay, cancellationToken);
            var count = Math.Min(Math.Min(buffer.Length, maxRead), content.Length - _position);
            if (count <= 0) return 0;
            content.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static async Task CheckLauncherSettingsAndWiringAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        var settingsPath = Path.Combine(testRoot, "settings.json");
        var settings = new SettingsStore(settingsPath);
        await settings.LoadAsync();
        Require(settings.Launcher.DefaultVersionIsolation == InheritChoice.On, "launcher-defaults", "isolation",
            settings.Launcher.DefaultVersionIsolation.ToString(), "On");
        Require(settings.Launcher.DefaultMemoryMode == MemoryMode.Auto, "launcher-defaults", "mem-mode",
            settings.Launcher.DefaultMemoryMode.ToString(), "Auto");
        Require(settings.Launcher.MaxConcurrentDownloads == 4, "launcher-defaults", "concurrency",
            settings.Launcher.MaxConcurrentDownloads.ToString(), "4");

        var edited = new LauncherRuntimeSettings
        {
            DefaultVersionIsolation = InheritChoice.Off,
            DefaultMemoryMode = MemoryMode.Custom,
            DefaultMemoryMb = 6144,
            AfterLaunch = AfterLaunchBehavior.MinimizeLauncher,
            MaxConcurrentDownloads = 6,
            ConfirmExitWithActiveWork = false
        };
        await settings.SaveLauncherAsync(edited);

        var reloaded = new SettingsStore(settingsPath);
        await reloaded.LoadAsync();
        Require(reloaded.Launcher.DefaultVersionIsolation == InheritChoice.Off, "launcher-reload", "isolation",
            reloaded.Launcher.DefaultVersionIsolation.ToString(), "Off");
        Require(reloaded.Launcher.DefaultMemoryMode == MemoryMode.Custom && reloaded.Launcher.DefaultMemoryMb == 6144,
            "launcher-reload", "memory", $"{reloaded.Launcher.DefaultMemoryMode}:{reloaded.Launcher.DefaultMemoryMb}", "Custom:6144");
        Require(reloaded.Launcher.AfterLaunch == AfterLaunchBehavior.MinimizeLauncher, "launcher-reload", "after-launch",
            reloaded.Launcher.AfterLaunch.ToString(), "MinimizeLauncher");
        Require(reloaded.Launcher.MaxConcurrentDownloads == 6, "launcher-reload", "concurrency",
            reloaded.Launcher.MaxConcurrentDownloads.ToString(), "6");
        Require(!reloaded.Launcher.ConfirmExitWithActiveWork, "launcher-reload", "confirm-exit",
            reloaded.Launcher.ConfirmExitWithActiveWork, false);

        var clampTest = new LauncherRuntimeSettings { DefaultMemoryMb = 128, MaxConcurrentDownloads = 99 };
        clampTest.Normalize();
        Require(clampTest.DefaultMemoryMb == 1024 && clampTest.MaxConcurrentDownloads == 8,
            "launcher-normalize", "clamp", $"{clampTest.DefaultMemoryMb}/{clampTest.MaxConcurrentDownloads}", "1024/8");

        var gameRoot = Path.Combine(testRoot, "game");
        var instanceDir = Path.Combine(gameRoot, "versions", "1.20.1");
        Directory.CreateDirectory(instanceDir);
        await File.WriteAllTextAsync(Path.Combine(instanceDir, "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner(),
            reloaded);
        await catalog.EnsureGameFolderAsync(gameRoot);
        var scanned = await catalog.RefreshAsync();
        var instance = scanned.Single();

        // Inherit follows global DefaultVersionIsolation = Off -> <gameRoot>/mods; On override -> <instance>/mods
        var sharedMods = catalog.ResolveInstanceFolder(instance, InstanceFolderKind.Mods);
        Require(string.Equals(sharedMods, Path.GetFullPath(Path.Combine(gameRoot, "mods")), StringComparison.OrdinalIgnoreCase),
            "launcher-global-isolation", "inherit-off", sharedMods, Path.Combine(gameRoot, "mods"));

        var isolatedSettings = new InstanceSettings { VersionIsolation = InheritChoice.On, MemoryMode = MemoryMode.Custom, MemoryMb = 8192 };
        await catalog.SaveSettingsAsync(instance, isolatedSettings);
        var isolatedMods = catalog.ResolveInstanceFolder(instance, InstanceFolderKind.Mods);
        Require(string.Equals(isolatedMods, Path.GetFullPath(Path.Combine(instanceDir, "mods")), StringComparison.OrdinalIgnoreCase),
            "launcher-global-isolation", "override-on", isolatedMods, Path.Combine(instanceDir, "mods"));

        var javaInstall = new JavaInstallation(
            Path.Combine(testRoot, "java", "bin"),
            new Version(21, 0, 2),
            JavaBrand.EclipseTemurin,
            MachineArchitecture.X64,
            Is64Bit: true,
            IsJre: false);
        var javaChoice = new ResolvedJavaChoice(javaInstall, Path.Combine(testRoot, "java", "bin", "java.exe"), []);
        var inheritLaunchOpts = GameLaunchService.BuildLaunchOptions(
            instance, new InstanceSettings { MemoryMode = MemoryMode.Inherit }, gameRoot, gameRoot, javaChoice, false, false, reloaded.Launcher);
        Require(inheritLaunchOpts.MaxMemoryMb == 6144, "launcher-global-memory", "inherit-custom", inheritLaunchOpts.MaxMemoryMb, 6144);
        var customLaunchOpts = GameLaunchService.BuildLaunchOptions(
            instance, new InstanceSettings { MemoryMode = MemoryMode.Custom, MemoryMb = 3072 }, gameRoot, gameRoot, javaChoice, false, false, reloaded.Launcher);
        Require(customLaunchOpts.MaxMemoryMb == 3072, "launcher-global-memory", "override-custom", customLaunchOpts.MaxMemoryMb, 3072);
        var runDirGlobalOff = GameLaunchService.ResolveRunDirectory(instance, gameRoot, new InstanceSettings { VersionIsolation = InheritChoice.Inherit }, reloaded.Launcher);
        Require(string.Equals(runDirGlobalOff, Path.GetFullPath(gameRoot), StringComparison.OrdinalIgnoreCase),
            "launcher-global-rundir", "inherit-off", runDirGlobalOff, Path.GetFullPath(gameRoot));
    }

    private static async Task CheckDownloadQueuePersistenceAndRangeResumeAsync(string testRoot)
    {
        Directory.CreateDirectory(testRoot);
        var tasksPath = Path.Combine(testRoot, "download-tasks.json");
        var logPath = Path.Combine(testRoot, "queue.log");
        var destDir = Path.Combine(testRoot, "downloads");
        Directory.CreateDirectory(destDir);

        // 1. Dynamic concurrency limit check
        var concQueue = new DownloadQueue(logPath, maxConcurrency: 1);
        Require(concQueue.MaxConcurrency == 1, "queue-concurrency", "initial", concQueue.MaxConcurrency, 1);
        var active = 0;
        var maxObserved = 0;
        var t1Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t2Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var t3Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        concQueue.Enqueue("c1", async ctx =>
        {
            var cur = Interlocked.Increment(ref active);
            maxObserved = Math.Max(maxObserved, cur);
            await t1Gate.Task.WaitAsync(ctx.CancellationToken);
            Interlocked.Decrement(ref active);
        });
        concQueue.Enqueue("c2", async ctx =>
        {
            var cur = Interlocked.Increment(ref active);
            maxObserved = Math.Max(maxObserved, cur);
            t2Entered.TrySetResult();
            await t1Gate.Task.WaitAsync(ctx.CancellationToken);
            Interlocked.Decrement(ref active);
        });
        await Task.Delay(80);
        Require(!t2Entered.Task.IsCompleted && maxObserved == 1, "queue-concurrency", "gated-at-1", t2Entered.Task.IsCompleted, false);
        concQueue.SetMaxConcurrency(3);
        concQueue.Enqueue("c3", _ => { t3Entered.TrySetResult(); return Task.CompletedTask; });
        await Task.WhenAll(t2Entered.Task, t3Entered.Task).WaitAsync(TimeSpan.FromSeconds(3));
        t1Gate.TrySetResult();

        // 2. HTTP in-flight Pause -> preserve .part -> persist across restart -> Range 206 Resume
        var payload = new byte[8192];
        for (var i = 0; i < payload.Length; i++) payload[i] = (byte)((i * 31) % 251);
        var sha1 = Convert.ToHexString(SHA1.HashData(payload)).ToLowerInvariant();
        var requestRanges = new ConcurrentQueue<string?>();
        var firstHalfServed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requestCount = 0;

        HttpMessageHandler CreateRangeHandler() => new FakeAsyncRouteHandler(async (request, ct) =>
        {
            var range = request.Headers.Range;
            requestRanges.Enqueue(range?.ToString());
            var count = Interlocked.Increment(ref requestCount);
            if (count == 1)
            {
                var stream = new PauseableHalfStream(payload, 2048, firstHalfServed);
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) };
                resp.Content.Headers.ContentLength = payload.Length;
                return await Task.FromResult(resp);
            }

            var from = (int)(range?.Ranges.FirstOrDefault()?.From ?? 0);
            var slice = payload[from..];
            var partial = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(slice)
            };
            if (from > 0)
                partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, payload.Length - 1, payload.Length);
            else
                partial.Content.Headers.ContentLength = slice.Length;
            return partial;
        });

        using var transport1 = new DownloadTransport(CreateRangeHandler(), Path.Combine(testRoot, "dl1.log"));
        var dlSettings1 = new DownloadSettingsStore(Path.Combine(testRoot, "s1.json"));
        await dlSettings1.LoadAsync();
        dlSettings1.Current.FileNameFormat = 4; // raw FileName
        await dlSettings1.SaveAsync(dlSettings1.Current);
        var installer1 = new CommunityResourceInstaller(transport1, dlSettings1);
        var queue1 = new DownloadQueue(logPath, tasksPath, 2);

        var file = new CommunityFile("modrinth", "p1", "f1", "sample-mod-1.0.jar", "sample-mod-1.0.jar",
            "https://example.invalid/sample-mod-1.0.jar", null, payload.Length,
            [new HashValue("sha1", sha1)], ["1.20.1"], ["fabric"], "release", DateTimeOffset.UtcNow, true);
        var spec = new PersistedDownloadSpec("CommunityDownloadOnly", CommunityResourceType.Mod, file, destDir, "Sample Mod");

        var taskId = queue1.Enqueue("下载 Sample Mod", async ctx =>
        {
            ctx.SetState(DownloadTaskState.Downloading);
            await installer1.DownloadOnlyAsync(file, destDir, CommunityResourceType.Mod, "Sample Mod", ctx.Report, ctx.CancellationToken);
            ctx.SetState(DownloadTaskState.Completed);
        }, spec);

        // Also enqueue a non-persisted-spec active task that gets interrupted
        var nonResumableGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var nonResumableId = queue1.Enqueue("不可恢复任务", async ctx =>
        {
            ctx.SetState(DownloadTaskState.Downloading);
            await nonResumableGate.Task.WaitAsync(ctx.CancellationToken);
        });

        await firstHalfServed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        Require(queue1.Pause(taskId), "queue-http-pause", "pause-returns-true", queue1.Get(taskId)?.State.ToString(), "Paused");
        var partPath = Path.Combine(destDir, "sample-mod-1.0.jar.part");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((!File.Exists(partPath) || new FileInfo(partPath).Length < 2048) && DateTime.UtcNow < deadline)
            await Task.Delay(30);
        Require(File.Exists(partPath) && new FileInfo(partPath).Length == 2048,
            "queue-http-pause", "part-preserved", File.Exists(partPath) ? new FileInfo(partPath).Length : -1, 2048);

        await queue1.FlushPersistenceAsync();
        nonResumableGate.TrySetCanceled();

        // Simulate fresh launcher restart with new Transport & DownloadQueue reading tasksPath
        using var transport2 = new DownloadTransport(CreateRangeHandler(), Path.Combine(testRoot, "dl2.log"));
        var dlSettings2 = new DownloadSettingsStore(Path.Combine(testRoot, "s2.json"));
        await dlSettings2.LoadAsync();
        dlSettings2.Current.FileNameFormat = 4;
        await dlSettings2.SaveAsync(dlSettings2.Current);
        var installer2 = new CommunityResourceInstaller(transport2, dlSettings2);

        var queue2 = new DownloadQueue(logPath, tasksPath, 2);
        queue2.RegisterOperationFactory(s => s.Kind == "CommunityDownloadOnly"
            ? async ctx =>
            {
                ctx.SetState(DownloadTaskState.Downloading);
                await installer2.DownloadOnlyAsync(s.File, s.Destination, s.ResourceType, s.DisplayTitle, ctx.Report, ctx.CancellationToken);
                ctx.SetState(DownloadTaskState.Completed);
            }
            : null);
        await queue2.LoadPersistedTasksAsync();

        var restored = queue2.Get(taskId);
        Require(restored is not null && restored.State == DownloadTaskState.Paused && queue2.CanResume(taskId),
            "queue-restart-restore", "resumable-paused", restored?.State.ToString(), "Paused");
        var restoredNonResumable = queue2.Get(nonResumableId);
        Require(restoredNonResumable is not null && restoredNonResumable.State == DownloadTaskState.Failed && !queue2.CanRetry(nonResumableId),
            "queue-restart-restore", "non-resumable-failed", restoredNonResumable?.State.ToString(), "Failed");

        Require(queue2.Resume(taskId), "queue-http-resume", "resume-started", true, true);
        deadline = DateTime.UtcNow.AddSeconds(5);
        while (queue2.Get(taskId)?.State is not (DownloadTaskState.Completed or DownloadTaskState.Failed or DownloadTaskState.Canceled) && DateTime.UtcNow < deadline)
            await Task.Delay(40);
        var finalState = queue2.Get(taskId);
        Require(finalState?.State == DownloadTaskState.Completed, "queue-http-resume", "completed", $"{finalState?.State}:{finalState?.Error}", "Completed");
        var finalBytes = await File.ReadAllBytesAsync(Path.Combine(destDir, "sample-mod-1.0.jar"));
        Require(finalBytes.SequenceEqual(payload), "queue-http-resume", "exact-payload", finalBytes.Length, payload.Length);
        Require(!File.Exists(partPath), "queue-http-resume", "part-cleaned", File.Exists(partPath), false);
        Require(requestRanges.Any(r => r == "bytes=2048-"), "queue-http-resume", "sent-range-2048", string.Join(",", requestRanges), "bytes=2048-");
    }

    private static async Task CheckInstanceResourceManagerAsync(string testRoot)
    {
        var gameRoot = Path.Combine(testRoot, "game");
        var instanceDir = Path.Combine(gameRoot, "versions", "1.20.1-Modded");
        var modsDir = Path.Combine(instanceDir, "mods");
        var rpDir = Path.Combine(instanceDir, "resourcepacks");
        var spDir = Path.Combine(instanceDir, "shaderpacks");
        var savesDir = Path.Combine(instanceDir, "saves", "TestWorld");
        Directory.CreateDirectory(modsDir);
        Directory.CreateDirectory(rpDir);
        Directory.CreateDirectory(spDir);
        Directory.CreateDirectory(savesDir);
        await File.WriteAllTextAsync(Path.Combine(instanceDir, "1.20.1-Modded.json"), "{\"id\":\"1.20.1-Modded\"}");

        await File.WriteAllBytesAsync(Path.Combine(modsDir, "sodium.jar"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["fabric.mod.json"] = System.Text.Encoding.UTF8.GetBytes("""{"schemaVersion":1,"id":"sodium","version":"0.5.8","name":"Sodium","description":"Modern rendering engine"}""")
        }));
        var tomlBytes = System.Text.Encoding.UTF8.GetBytes("""
            modLoader="javafml"
            [[mods]]
            modId="example_dup"
            version="${file.jarVersion}"
            displayName="Example Dup"
            description="Dup mod"
            """);
        var mfBytes = System.Text.Encoding.UTF8.GetBytes("Manifest-Version: 1.0\r\nImplementation-Version: 2.3.4\r\n");
        var multilineTomlBytes = System.Text.Encoding.UTF8.GetBytes("""
            modLoader="javafml"
            [[mods]]
            modId="multiline_mod"
            version="1.0.0"
            displayName="Multiline Mod"
            description='''
            First line of description
            Second line of description
            '''
            """);
        await File.WriteAllBytesAsync(Path.Combine(modsDir, "multi.jar"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["META-INF/mods.toml"] = multilineTomlBytes
        }));
        await File.WriteAllBytesAsync(Path.Combine(modsDir, "dup-a.jar"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["META-INF/mods.toml"] = tomlBytes,
            ["META-INF/MANIFEST.MF"] = mfBytes
        }));
        await File.WriteAllBytesAsync(Path.Combine(modsDir, "dup-b.jar"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["META-INF/mods.toml"] = tomlBytes,
            ["META-INF/MANIFEST.MF"] = mfBytes
        }));
        await File.WriteAllBytesAsync(Path.Combine(modsDir, "old.jar.disabled"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["mcmod.info"] = System.Text.Encoding.UTF8.GetBytes("""[{"modid":"old_mod","name":"Legacy Mod","version":"1.0","description":"Old desc"}]""")
        }));

        await File.WriteAllBytesAsync(Path.Combine(rpDir, "Faithful.zip"), CreateZipBytes(new Dictionary<string, byte[]>
        {
            ["pack.mcmeta"] = System.Text.Encoding.UTF8.GetBytes("""{"pack":{"pack_format":15,"description":"Crisp textures"}}""")
        }));
        await File.WriteAllBytesAsync(Path.Combine(rpDir, "Unused.zip.disabled"), CreateZipBytes(new Dictionary<string, byte[]>()));
        await File.WriteAllBytesAsync(Path.Combine(spDir, "Complementary.zip"), CreateZipBytes(new Dictionary<string, byte[]>()));
        await File.WriteAllBytesAsync(Path.Combine(savesDir, "level.dat"), [1, 2, 3, 4]);

        var catalog = new InstanceCatalog(
            new JsonInstanceLibraryStore(Path.Combine(testRoot, "library.json"), Path.Combine(testRoot, "legacy.json")),
            new InstanceScanner());
        await catalog.EnsureGameFolderAsync(gameRoot);
        var instances = await catalog.RefreshAsync();
        var instance = instances.Single();

        var modScan = InstanceResourceManager.Scan(catalog, instance, InstanceResourceKind.Mods);
        Require(modScan.Items.Count == 5, "res-mods", "count", modScan.Items.Count, 5);
        var multilineMod = modScan.Items.Single(i => i.ModId == "multiline_mod");
        Require(multilineMod.Description == "First line of description Second line of description",
            "res-mods", "multiline-toml-desc", multilineMod.Description, "First line of description Second line of description");
        Require(modScan.DuplicateModIds.SequenceEqual(["example_dup"], StringComparer.OrdinalIgnoreCase),
            "res-mods", "duplicates", string.Join(",", modScan.DuplicateModIds), "example_dup");
        var sodium = modScan.Items.Single(i => i.ModId == "sodium");
        Require(sodium.DisplayName == "Sodium" && sodium.LoaderHint == "Fabric" && sodium.Version == "0.5.8" && sodium.IsEnabled,
            "res-mods", "sodium-meta", $"{sodium.DisplayName}/{sodium.LoaderHint}/{sodium.Version}/{sodium.IsEnabled}", "Sodium/Fabric/0.5.8/True");
        var dup = modScan.Items.First(i => i.ModId == "example_dup");
        Require(dup.IsDuplicateModId && dup.Version == "2.3.4" && dup.LoaderHint == "Forge",
            "res-mods", "manifest-version-and-dup", $"{dup.Version}/{dup.IsDuplicateModId}", "2.3.4/True");
        var legacy = modScan.Items.Single(i => i.ModId == "old_mod");
        Require(!legacy.IsEnabled && legacy.CanToggleEnable, "res-mods", "disabled-jar", legacy.IsEnabled, false);

        var disabledPath = InstanceResourceManager.ToggleEnable(sodium.FullPath);
        Require(disabledPath.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase) && File.Exists(disabledPath),
            "res-mods", "toggle-disable", disabledPath, "*.jar.disabled");
        var reenabledPath = InstanceResourceManager.ToggleEnable(disabledPath);
        Require(reenabledPath.EndsWith("sodium.jar", StringComparison.OrdinalIgnoreCase) && File.Exists(reenabledPath),
            "res-mods", "toggle-enable", reenabledPath, "*sodium.jar");

        var rpScan = InstanceResourceManager.Scan(catalog, instance, InstanceResourceKind.ResourcePacks);
        Require(rpScan.Items.Count == 2 && rpScan.Items.Any(i => i.Description == "Crisp textures" && i.IsEnabled)
            && rpScan.Items.Any(i => i.FileName == "Unused.zip.disabled" && !i.IsEnabled),
            "res-rp", "scan", rpScan.Items.Count, 2);
        var spScan = InstanceResourceManager.Scan(catalog, instance, InstanceResourceKind.ShaderPacks);
        Require(spScan.Items.Count == 1 && spScan.Items[0].FileName == "Complementary.zip", "res-sp", "scan", spScan.Items.Count, 1);
        var saveScan = InstanceResourceManager.Scan(catalog, instance, InstanceResourceKind.Saves);
        Require(saveScan.Items.Count == 1 && saveScan.Items[0].FileName == "TestWorld" && saveScan.Items[0].IsDirectory,
            "res-saves", "scan", saveScan.Items.Count, 1);
    }

    private static async Task CheckLiveOAuthPreflightAsync()
    {
        using var auth = new MicrosoftAuthService();
        var prompt = await auth.RequestDeviceCodeAsync();
        Require(!string.IsNullOrWhiteSpace(prompt.DeviceCode) && !string.IsNullOrWhiteSpace(prompt.UserCode),
            "live-oauth-preflight", "devicecode", prompt.UserCode, "non-empty device_code and user_code");
        Console.WriteLine($"LIVE OAUTH PREFLIGHT OK: verification_uri={prompt.VerificationUri}, user_code={prompt.UserCode}");
    }

    private static async Task CheckLiveOAuthInteractiveAsync()
    {
        using var auth = new MicrosoftAuthService();
        var prompt = await auth.RequestDeviceCodeAsync();
        Console.WriteLine($"请在浏览器打开 {prompt.VerificationUri} 并输入代码：{prompt.UserCode}");
        var progress = new Progress<string>(msg => Console.WriteLine($"  [OAuth] {msg}"));
        var tokens = await auth.PollDeviceCodeTokenAsync(prompt, progress);
        var stageProgress = new Progress<AuthStageTrace>(trace =>
            Console.WriteLine($"  [{trace.StageKey}] ok={trace.Succeeded} status={trace.HttpStatusCode} ({trace.ElapsedMs}ms): {trace.Detail}"));
        var chain = await auth.CompleteChainFromMicrosoftTokenAsync(tokens, stageProgress);
        Console.WriteLine($"LIVE OAUTH RESULT: outcome={chain.Outcome}, summary={chain.Summary}");
        Require(chain.Outcome is MicrosoftAuthOutcome.Authenticated or MicrosoftAuthOutcome.LoginWithXboxForbidden,
            "live-oauth", "outcome", chain.Outcome.ToString(), "Authenticated or LoginWithXboxForbidden (403)");
    }

    private sealed class FakeAsyncRouteHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    private sealed class PauseableHalfStream(byte[] payload, int pauseAfterBytes, TaskCompletionSource signaled) : Stream
    {
        private int _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => payload.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_pos >= pauseAfterBytes)
            {
                signaled.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            var toCopy = Math.Min(buffer.Length, pauseAfterBytes - _pos);
            payload.AsMemory(_pos, toCopy).CopyTo(buffer);
            _pos += toCopy;
            if (_pos >= pauseAfterBytes) signaled.TrySetResult();
            return toCopy;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
