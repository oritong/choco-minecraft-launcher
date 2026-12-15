using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

/// <summary>Compatibility facade over the shared settings document.</summary>
public sealed class DownloadSettingsStore
{
    private readonly SettingsStore _settings;
    public DownloadSettingsStore(string path) { SettingsPath = path; _settings = new SettingsStore(path); }
    public DownloadSettingsStore(SettingsStore settings, string path) { SettingsPath = path; _settings = settings; }
    public LauncherDownloadSettings Current => _settings.Download;
    public string SettingsPath { get; }
    public Task LoadAsync(CancellationToken cancellationToken = default) => _settings.LoadAsync(cancellationToken);
    public Task SaveAsync(LauncherDownloadSettings settings, CancellationToken cancellationToken = default) => _settings.SaveDownloadAsync(settings, cancellationToken);
}
