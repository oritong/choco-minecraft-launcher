using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Diagnostics;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JsonObject _root = new();

    public SettingsStore(string path) => _path = path;

    public LauncherDownloadSettings Download { get; private set; } = LauncherDownloadSettings.Defaults();
    public JavaSettings Java { get; private set; } = new();
    public AppearanceSettings Appearance { get; private set; } = AppearanceSettings.Defaults();
    public AccountSettings Accounts { get; private set; } = new();
    public ToolSettings Tools { get; private set; } = new();
    public LauncherRuntimeSettings Launcher { get; private set; } = LauncherRuntimeSettings.Defaults();
    public SettingsSection LastSettingsSection { get; private set; } = SettingsSection.Java;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_path))
            {
                _root = new JsonObject();
                Download = LauncherDownloadSettings.Defaults();
                Java = new JavaSettings();
                Appearance = AppearanceSettings.Defaults();
                Accounts = new AccountSettings();
                Tools = new ToolSettings();
                Launcher = LauncherRuntimeSettings.Defaults();
                LastSettingsSection = SettingsSection.Java;
                await SaveCoreAsync(cancellationToken);
                return;
            }

            try
            {
                _root = JsonNode.Parse(await File.ReadAllTextAsync(_path, cancellationToken)) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                var backup = _path + ".bak";
                _root = File.Exists(backup)
                    ? JsonNode.Parse(await File.ReadAllTextAsync(backup, cancellationToken)) as JsonObject ?? new JsonObject()
                    : new JsonObject();
            }

            Download = GetNode(_root, "download")?.Deserialize<LauncherDownloadSettings>(JsonOptions)
                ?? _root.Deserialize<LauncherDownloadSettings>(JsonOptions)
                ?? LauncherDownloadSettings.Defaults();
            Java = GetNode(_root, "java")?.Deserialize<JavaSettings>(JsonOptions) ?? new JavaSettings();
            Java.Entries ??= [];
            Appearance = GetNode(_root, "appearance")?.Deserialize<AppearanceSettings>(JsonOptions) ?? AppearanceSettings.Defaults();
            Appearance.Normalize();
            Accounts = GetNode(_root, "accounts")?.Deserialize<AccountSettings>(JsonOptions) ?? new AccountSettings();
            Accounts.Accounts ??= [];
            Tools = GetNode(_root, "tools")?.Deserialize<ToolSettings>(JsonOptions) ?? new ToolSettings();
            Launcher = GetNode(_root, "launcher")?.Deserialize<LauncherRuntimeSettings>(JsonOptions) ?? LauncherRuntimeSettings.Defaults();
            Launcher.Normalize();
            var ui = GetNode(_root, "ui") as JsonObject;
            var section = ui is null ? null : GetNode(ui, "lastSettingsSection")?.GetValue<string>();
            LastSettingsSection = Enum.TryParse<SettingsSection>(section, true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : SettingsSection.Java;
            Normalize(Download);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveDownloadAsync(LauncherDownloadSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Normalize(settings);
            Download = settings;
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveJavaAsync(JavaSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Java = settings;
            Java.Entries ??= [];
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAppearanceAsync(AppearanceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var normalized = settings.Clone();
            normalized.Normalize();
            Appearance = normalized;
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAccountsAsync(AccountSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            settings.Accounts ??= [];
            Accounts = settings;
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveToolsAsync(ToolSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Tools = new ToolSettings
            {
                VsCodePath = string.IsNullOrWhiteSpace(settings.VsCodePath) ? null : settings.VsCodePath.Trim()
            };
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveLauncherAsync(LauncherRuntimeSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var normalized = settings.Clone();
            normalized.Normalize();
            Launcher = normalized;
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task SaveLastSettingsSectionAsync(SettingsSection section, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(section)) return;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            LastSettingsSection = section;
            await SaveCoreAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    private async Task SaveCoreAsync(CancellationToken cancellationToken)
    {
        SetCanonical(_root, "schemaVersion", JsonValue.Create(2));
        SetCanonical(_root, "download", JsonSerializer.SerializeToNode(Download, JsonOptions));
        SetCanonical(_root, "java", JsonSerializer.SerializeToNode(Java, JsonOptions));
        SetCanonical(_root, "appearance", JsonSerializer.SerializeToNode(Appearance, JsonOptions));
        if (Accounts.Accounts.Count > 0 || !string.IsNullOrWhiteSpace(Accounts.SelectedAccountId) || GetNode(_root, "accounts") is not null)
            SetCanonical(_root, "accounts", JsonSerializer.SerializeToNode(Accounts, JsonOptions));
        if (!string.IsNullOrWhiteSpace(Tools.VsCodePath) || GetNode(_root, "tools") is not null)
            SetCanonical(_root, "tools", JsonSerializer.SerializeToNode(Tools, JsonOptions));
        SetCanonical(_root, "launcher", JsonSerializer.SerializeToNode(Launcher, JsonOptions));
        var ui = GetNode(_root, "ui") as JsonObject ?? new JsonObject();
        SetCanonical(ui, "lastSettingsSection", JsonValue.Create(LastSettingsSection.ToString()));
        SetCanonical(_root, "ui", ui);

        var directory = Path.GetDirectoryName(_path) ?? throw new InvalidOperationException("无法确定设置目录。");
        Directory.CreateDirectory(directory);
        var temporary = _path + ".tmp";
        if (File.Exists(_path)) File.Copy(_path, _path + ".bak", true);
        try
        {
            await File.WriteAllTextAsync(temporary, _root.ToJsonString(JsonOptions), cancellationToken);
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Normalize(LauncherDownloadSettings settings)
    {
        settings.SchemaVersion = 2;
        if (!Enum.IsDefined(settings.FileSource)) settings.FileSource = DownloadPolicy.OfficialWithMirrorFallback;
        if (!Enum.IsDefined(settings.VersionSource)) settings.VersionSource = DownloadPolicy.OfficialWithMirrorFallback;
        if (!Enum.IsDefined(settings.CommunitySource)) settings.CommunitySource = DownloadPolicy.OfficialWithMirrorFallback;
        if (settings.FileNameFormat is < 0 or > 4) settings.FileNameFormat = 1;
    }

    private static JsonNode? GetNode(JsonObject value, string name) =>
        value.FirstOrDefault(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static void SetCanonical(JsonObject value, string name, JsonNode? node)
    {
        foreach (var key in value.Select(pair => pair.Key).Where(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase)).ToArray())
            value.Remove(key);
        value[name] = node;
    }
}
