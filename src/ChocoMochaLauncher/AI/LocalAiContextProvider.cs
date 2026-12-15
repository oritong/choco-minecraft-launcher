using ChocoMochaLauncher.Services;

namespace ChocoMochaLauncher.AI;

/// <summary>Creates a small, privacy-conscious summary without credentials, file paths, or mod contents.</summary>
public sealed class LocalAiContextProvider(IProfileStore profileStore) : IAiContextProvider
{
    public async Task<AiContextSnapshot> CreateSnapshotAsync(string currentPage, CancellationToken cancellationToken = default)
    {
        var profiles = await profileStore.GetAllAsync(cancellationToken);
        return new AiContextSnapshot(
            "0.1.0",
            currentPage,
            profiles.Select(profile => new AiProfileSummary(profile.Name, profile.CreatedAt)).ToArray());
    }
}
