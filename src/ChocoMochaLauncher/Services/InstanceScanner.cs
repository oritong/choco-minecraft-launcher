using System.IO;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class InstanceScanner
{
    private const long MaximumVersionJsonBytes = 4 * 1024 * 1024;

    public Task<IReadOnlyList<MinecraftInstance>> ScanAsync(GameFolder folder, CancellationToken cancellationToken = default) =>
        Task.Run(() => Scan(folder, cancellationToken), cancellationToken);

    private static IReadOnlyList<MinecraftInstance> Scan(GameFolder folder, CancellationToken cancellationToken)
    {
        var result = new List<MinecraftInstance>();
        var versionsPath = Path.Combine(folder.Path, "versions");
        string[] directories;
        try
        {
            if (!Directory.Exists(versionsPath)) return result;
            directories = Directory.GetDirectories(versionsPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PathTooLongException)
        {
            return result;
        }

        foreach (var directory in directories.OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(ReadVersion(folder, directory));
        }

        return result;
    }

    private static MinecraftInstance ReadVersion(GameFolder folder, string directory)
    {
        var versionFolderName = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var jsonPath = Path.Combine(directory, versionFolderName + ".json");
        var discoveredAt = DateTimeOffset.UtcNow;
        if (!File.Exists(jsonPath))
        {
            return Broken(folder, versionFolderName, directory, discoveredAt, "缺少版本 JSON");
        }

        try
        {
            if (new FileInfo(jsonPath).Length > MaximumVersionJsonBytes)
            {
                return Broken(folder, versionFolderName, directory, discoveredAt, "版本 JSON 过大");
            }

            var metadata = VersionMetadataParser.Parse(directory, versionFolderName);
            var installMetadataPath = Path.Combine(directory, ".choco", "install.json");
            var installKind = File.Exists(Path.Combine(directory, ".choco", "modpack.json")) ? "modpack" : null;
            var installStatus = "completed";
            if (File.Exists(installMetadataPath))
            {
                try
                {
                    using var installMetadata = JsonDocument.Parse(File.ReadAllText(installMetadataPath), new JsonDocumentOptions { MaxDepth = 16 });
                    installKind ??= GetString(installMetadata.RootElement, "kind");
                    installStatus = GetString(installMetadata.RootElement, "status") ?? "completed";
                }
                catch (JsonException)
                {
                    return Broken(folder, versionFolderName, directory, discoveredAt, "安装元数据损坏");
                }
            }
            if (!installStatus.Equals("completed", StringComparison.OrdinalIgnoreCase))
                return new MinecraftInstance(folder.Id, folder.DisplayName, versionFolderName, directory, versionFolderName,
                    metadata.MinecraftVersion, metadata.Loader, metadata.LoaderVersion, true,
                    $"安装状态：{installStatus}。请查看 .choco/install.json 中的错误信息。", discoveredAt, installKind, installStatus,
                    metadata.OptiFineVersion, metadata.VersionKind);
            return new MinecraftInstance(
                folder.Id,
                folder.DisplayName,
                versionFolderName,
                directory,
                versionFolderName,
                metadata.MinecraftVersion,
                metadata.Loader,
                metadata.LoaderVersion,
                false,
                null,
                discoveredAt,
                installKind,
                installStatus,
                metadata.OptiFineVersion,
                metadata.VersionKind);
        }
        catch (JsonException)
        {
            return Broken(folder, versionFolderName, directory, discoveredAt, "版本 JSON 格式错误");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PathTooLongException)
        {
            return Broken(folder, versionFolderName, directory, discoveredAt, "无法读取版本 JSON");
        }
    }
    private static MinecraftInstance Broken(GameFolder folder, string name, string path, DateTimeOffset discoveredAt, string error) =>
        new(folder.Id, folder.DisplayName, name, path, name, null, "未知", null, true, error, discoveredAt,
            VersionKind: InstanceVersionKind.Unknown);

    private static string? GetString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
