namespace ChocoMochaLauncher.AI;

/// <summary>Only the current message and an explicitly prepared context snapshot cross the AI boundary.</summary>
public sealed record AiRequest(string Message, AiContextSnapshot Context);

public sealed record AiResponse(string Message);

public sealed record AiContextSnapshot(
    string AppVersion,
    string CurrentPage,
    IReadOnlyList<AiProfileSummary> Profiles);

public sealed record AiProfileSummary(string Name, DateTimeOffset CreatedAt);

public sealed record AiActionDescriptor(string Id, string DisplayName, bool RequiresUserConfirmation);

public sealed record AiActionCommand(
    string ActionId,
    IReadOnlyDictionary<string, string> Arguments,
    bool UserConfirmed);

public sealed record AiActionResult(bool Succeeded, string Message);

public interface IAiAssistantService
{
    bool IsConfigured { get; }
    string ProviderName { get; }
    Task<AiResponse> SendAsync(AiRequest request, CancellationToken cancellationToken = default);
}

public interface IAiContextProvider
{
    Task<AiContextSnapshot> CreateSnapshotAsync(string currentPage, CancellationToken cancellationToken = default);
}

/// <summary>Provides a constrained action boundary. Implementations must enforce confirmation and an allow-list.</summary>
public interface IAiActionDispatcher
{
    IReadOnlyList<AiActionDescriptor> GetAvailableActions();
    Task<AiActionResult> DispatchAsync(AiActionCommand command, CancellationToken cancellationToken = default);
}
