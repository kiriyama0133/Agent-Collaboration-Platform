using MafService.Application.Boundaries.ConfigureAIProvider;

namespace MafService.WebApi.Hubs;

// SignalR 侧 Presenter：只保存用例结果，由 hub 读取后下发
public sealed class AiProviderHubPresenter : IOutputPort
{
    public AiProviderConfigDto? Result { get; private set; }
    public string? ErrorMessage { get; private set; }

    public void Error(string message) => ErrorMessage = message;

    public void Standard(ConfigureAIProviderOutput output)
        => Result = new AiProviderConfigDto(
            output.Endpoint,
            output.ModelId,
            output.AgentName,
            output.ConfiguredAtUtc);
}
