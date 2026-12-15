using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public interface ICommunityCatalog
{
    CommunitySource Source { get; }
    bool IsConfigured { get; }
    Task<CommunityProviderSearchPage> SearchAsync(CommunitySearchRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CommunityFile>> GetFilesAsync(CommunityProject project, string? minecraftVersion, string? loader, CancellationToken cancellationToken = default);
}
