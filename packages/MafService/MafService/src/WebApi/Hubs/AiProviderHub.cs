using System.Diagnostics.CodeAnalysis;
using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Exceptions;
using MafService.Application.Services;
using MassTransit.Mediator;
using Microsoft.AspNetCore.SignalR;

namespace MafService.WebApi.Hubs;

// 模型提供商配置的 SignalR 适配层：读当前配置直接取客户端状态，写入走 ConfigureAIProvider 用例
// Hub 方法名即 SignalR 协议契约，不能加 Async 后缀
[SuppressMessage("Roslynator", "RCS1046:Add suffix 'Async' to asynchronous method name", Justification = "SignalR hub method names are the wire protocol contract.")]
public sealed class AiProviderHub(
    IScopedMediator mediator,
    AiProviderHubPresenter presenter,
    IDynamicChatClient chatClient,
    ILogger<AiProviderHub> logger) : Hub
{
    private const string AgentName = "maf-assistant";

    // 参数必须与前端 invoke 的实参一一对应；ApiKey 只在内存里，后端永不回传
    public AiProviderConfigDto GetProviderConfig()
    {
        var current = chatClient.CurrentConfig;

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
        catch (InputValidationException exception)
        {
            throw new HubException(exception.Message);
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            logger.LogError(exception, "Failed to configure AI provider {Endpoint} / {ModelId}", endpoint, modelId);
            throw new HubException($"模型配置失败：{exception.Message}");
        }

        return presenter.Result
            ?? throw new HubException(presenter.ErrorMessage ?? "模型配置未生效");
    }

    private bool IsClientAbort(Exception exception)
        => exception is OperationCanceledException && Context.ConnectionAborted.IsCancellationRequested;
}
