using System.IO;
using System.Text.Json;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>Stores profile metadata only; Minecraft assets, credentials, and paths are not stored here.</summary>
public sealed class JsonProfileStore(string filePath, bool readOnly = false) : IProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SemaphoreSlim _gate = new(1, 1);
    public bool IsReadOnly => readOnly;

    public async Task<IReadOnlyList<LauncherProfile>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await ReadCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<LauncherProfile> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        if (readOnly) throw new InvalidOperationException("旧版实例条目是只读数据；新实例请从下载中心安装。 ");
        var normalizedName = name.Trim();
        if (normalizedName.Length is < 1 or > 40)
        {
            throw new ArgumentException("实例名称需要在 1 到 40 个字符之间。", nameof(name));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var profiles = (await ReadCoreAsync(cancellationToken)).ToList();
            if (profiles.Any(profile => string.Equals(profile.Name, normalizedName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("已经有同名实例，请换一个名称。");
            }

            var created = new LauncherProfile(Guid.NewGuid(), normalizedName, DateTimeOffset.Now);
            profiles.Insert(0, created);
            await WriteCoreAsync(profiles, cancellationToken);
            return created;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (readOnly) throw new InvalidOperationException("旧版实例条目是只读数据，不能删除。 ");
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var profiles = (await ReadCoreAsync(cancellationToken)).ToList();
            if (profiles.RemoveAll(profile => profile.Id == id) > 0)
            {
                await WriteCoreAsync(profiles, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<LauncherProfile>> ReadCoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return [];
        }

        await using var stream = File.OpenRead(filePath);
        var profiles = await JsonSerializer.DeserializeAsync<List<LauncherProfile>>(stream, JsonOptions, cancellationToken);
        return profiles ?? [];
    }

    private async Task WriteCoreAsync(IReadOnlyList<LauncherProfile> profiles, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(filePath)
            ?? throw new InvalidOperationException("无法确定启动器数据目录。");
        Directory.CreateDirectory(directory);

        var temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, profiles, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
