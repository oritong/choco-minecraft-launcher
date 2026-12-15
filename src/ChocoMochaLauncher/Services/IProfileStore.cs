using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public interface IProfileStore
{
    bool IsReadOnly => false;
    Task<IReadOnlyList<LauncherProfile>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<LauncherProfile> CreateAsync(string name, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
