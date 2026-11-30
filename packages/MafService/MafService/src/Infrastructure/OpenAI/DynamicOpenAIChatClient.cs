using MafService.Application.Interfaces;
using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace MafService.Infrastructure.OpenAI;

/// <summary>
/// Hot-swappable <see cref="IDynamicChatClient"/> backed by <see cref="IAPIProviderFactory"/>.
/// 只做协议往返：消息记忆、工具循环、落库都归调用方.
/// </summary>
public sealed class DynamicOpenAIChatClient : IDynamicChatClient
{
    private readonly IAPIProviderFactory _providerFactory;
    private readonly Lock _lock = new();
    private CustomOpenAIConfig _currentConfig;
    private IChatClient _innerClient;

    public DynamicOpenAIChatClient(
        IAPIProviderFactory providerFactory,
        IConfiguration configuration)
    {
        _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));

        _currentConfig = new CustomOpenAIConfig
        {
            Endpoint = configuration["OpenAI:Endpoint"] ?? "https://api.openai.com/v1",
            ApiKey = configuration["OpenAI:ApiKey"] ?? "sk-dev-placeholder",
            ModelId = configuration["OpenAI:ModelId"] ?? "gpt-4o-mini"
        };

        _innerClient = _providerFactory.CreateCustomOpenAICompatibleClient(_currentConfig);
    }

    public CustomOpenAIConfig CurrentConfig
    {
        get
        {
            lock (_lock)
            {
                return _currentConfig;
            }
        }
    }

    public void UpdateConfig(CustomOpenAIConfig newConfig)
    {
        ArgumentNullException.ThrowIfNull(newConfig);

        var newClient = _providerFactory.CreateCustomOpenAICompatibleClient(newConfig);

        lock (_lock)
        {
            _currentConfig = newConfig;
            _innerClient = newClient;
        }
    }

    private IChatClient ActiveClient
    {
        get
        {
            lock (_lock)
            {
                return _innerClient;
            }
        }
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => ActiveClient.GetResponseAsync(messages, options, cancellationToken);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
        => ActiveClient.GetStreamingResponseAsync(messages, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null)
        => ActiveClient.GetService(serviceType, serviceKey);

    public void Dispose()
    {
        lock (_lock)
        {
            _innerClient.Dispose();
        }
    }
}
