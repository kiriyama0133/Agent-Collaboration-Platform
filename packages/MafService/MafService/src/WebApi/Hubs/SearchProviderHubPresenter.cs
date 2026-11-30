using MafService.Application.Boundaries.ConfigureSearchProvider;

namespace MafService.WebApi.Hubs;

// SignalR 侧 Presenter：只保存用例结果，由 hub 读取后下发
public sealed class SearchProviderHubPresenter : IOutputPort
{
    public SearchProviderConfigDto? Result { get; private set; }
    public string? ErrorMessage { get; private set; }

    public void Error(string message) => ErrorMessage = message;

    public void Standard(ConfigureSearchProviderOutput output)
        => Result = new SearchProviderConfigDto(
            output.ProviderId,
            output.Endpoint,
            output.MaxResults,
            output.HasApiKey);
}
