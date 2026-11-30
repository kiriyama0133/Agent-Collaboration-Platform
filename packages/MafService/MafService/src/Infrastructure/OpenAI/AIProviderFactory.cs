using System.ClientModel;
using System.ClientModel.Primitives;
using MafService.Application.Interfaces;
using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;
using OpenAI;

namespace MafService.Infrastructure.OpenAI;

public class AIProviderFactory : IAPIProviderFactory
{
    // 客户端按轮现建，连接池必须共用：否则每轮一条新 handler，连接很快耗光
    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    })
    {
        // 超时统一交给 OpenAIClientOptions.NetworkTimeout，别让两条超时规则互相抢先
        Timeout = Timeout.InfiniteTimeSpan
    };

    public IChatClient CreateCustomOpenAICompatibleClient(CustomOpenAIConfig config)
    {
        AiProviderConfigGuard.EnsureUsable(config);

        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(config.Endpoint),
            Transport = new HttpClientPipelineTransport(SharedHttpClient)
        };

        if (config.NetworkTimeout.HasValue)
        {
            options.NetworkTimeout = config.NetworkTimeout.Value;
        }

        return new OpenAIClient(new ApiKeyCredential(config.ApiKey), options)
            .GetChatClient(config.ModelId)
            .AsIChatClient();
    }
}
