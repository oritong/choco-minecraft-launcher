namespace ChocoMochaLauncher.AI;

/// <summary>Default offline placeholder. It performs no network requests.</summary>
public sealed class UnavailableAiAssistantService : IAiAssistantService
{
    public bool IsConfigured => false;
    public string ProviderName => "未配置";

    public Task<AiResponse> SendAsync(AiRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AiResponse("AI 服务尚未配置。接入后，助手会在用户授权的范围内读取当前页面摘要。"));
    }
}

/// <summary>No assistant-controlled actions are enabled in this prototype.</summary>
public sealed class UnavailableAiActionDispatcher : IAiActionDispatcher
{
    public IReadOnlyList<AiActionDescriptor> GetAvailableActions() => [];

    public Task<AiActionResult> DispatchAsync(AiActionCommand command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AiActionResult(false, "当前版本没有启用 AI 操作。"));
    }
}
