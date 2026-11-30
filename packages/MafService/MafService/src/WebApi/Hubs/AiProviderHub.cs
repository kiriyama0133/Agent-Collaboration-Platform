using System.Diagnostics.CodeAnalysis;
using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Boundaries.ConfigureSearchProvider;
using MafService.Application.Services;
using MafService.WebApi.Errors;
using MassTransit.Mediator;
using Microsoft.AspNetCore.SignalR;

namespace MafService.WebApi.Hubs;

// 提供商配置的 SignalR 适配层：模型与搜索共用一条连接，读当前配置直接取 settings，写入走用例
// Hub 方法名即 SignalR 协议契约，不能加 Async 后缀
[SuppressMessage("Roslynator", "RCS1046:Add suffix 'Async' to asynchronous method name", Justification = "SignalR hub method names are the wire protocol contract.")]
public sealed class AiProviderHub(
    IScopedMediator mediator,
    AiProviderHubPresenter presenter,
    SearchProviderHubPresenter searchPresenter,
    IAiProviderSettings settings,
    ISearchProviderSettings searchSettings,
    ILogger<AiProviderHub> logger) : Hub
{
    private const string AgentName = "maf-assistant";

    // 参数必须与前端 invoke 的实参一一对应；ApiKey 只在内存里，后端永不回传
    public AiProviderConfigDto GetProviderConfig()
    {
        var current = settings.Current;

        return new AiProviderConfigDto(current.Endpoint, current.ModelId, AgentName, DateTime.UtcNow);
    }

    public async Task<AiProviderConfigDto> SetProviderConfig(
        string endpoint,
        string apiKey,
        string modelId,
        int? timeoutSeconds)
    {
        try
        {
            var timeout = timeoutSeconds is > 0 ? TimeSpan.FromSeconds(timeoutSeconds.Value) : (TimeSpan?)null;
            await mediator.Send(
                new ConfigureAIProviderInput(endpoint, apiKey, modelId, timeout),
                Context.ConnectionAborted);
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            logger.LogError(exception, "Failed to configure AI provider {Endpoint} / {ModelId}", endpoint, modelId);
            throw ChatErrorTranslator.ToHubException(exception);
        }

        return presenter.Result
            ?? throw new HubException(presenter.ErrorMessage ?? "模型配置未生效");
    }

    public SearchProviderConfigDto GetSearchConfig()
    {
        var current = searchSettings.Current;

        return new SearchProviderConfigDto(
            current.ProviderId,
            current.Endpoint,
            current.MaxResults,
            current.ApiKey.Length > 0);
    }

    // apiKey 允许为空：服务商没变时沿用已保存的 Key，改条数或地址不必重填
    public async Task<SearchProviderConfigDto> SetSearchConfig(
        string providerId,
        string apiKey,
        string endpoint,
        int maxResults)
    {
        try
        {
            await mediator.Send(
                new ConfigureSearchProviderInput(providerId, apiKey, endpoint, maxResults),
                Context.ConnectionAborted);
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            logger.LogError(exception, "Failed to configure search provider {ProviderId}", providerId);
            throw ChatErrorTranslator.ToHubException(exception);
        }

        return searchPresenter.Result
            ?? throw new HubException(searchPresenter.ErrorMessage ?? "搜索配置未生效");
    }

    private bool IsClientAbort(Exception exception)
        => exception is OperationCanceledException && Context.ConnectionAborted.IsCancellationRequested;
}
