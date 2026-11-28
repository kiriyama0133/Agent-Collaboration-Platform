using System.ClientModel;
using MafService.Application.Interfaces;
using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI;

namespace MafService.Infrastructure.OpenAI;

public class AIProviderFactory(IConfiguration configuration) : IAPIProviderFactory
{
    private readonly IConfiguration _configuration = configuration;

    public IChatClient CreateClient(string providerName, string modelId)
    {
        return providerName.ToLowerInvariant() switch
        {
            "openai" => new OpenAIClient(_configuration["AI:OpenAI:ApiKey"] ?? string.Empty)
                .GetChatClient(modelId)
                .AsIChatClient(),

            _ => throw new NotSupportedException($"Provider '{providerName}' is not supported.")
        };
    }

    public IChatClient CreateCustomOpenAICompatibleClient(CustomOpenAIConfig config)
    {
        var opt = new OpenAIClientOptions
        {
            Endpoint = new Uri(config.Endpoint)
        };

        if (config.NetworkTimeout.HasValue)
        {
            opt.NetworkTimeout = config.NetworkTimeout.Value;
        }

        var openAiClient = new OpenAIClient(
            new ApiKeyCredential(config.ApiKey),
            opt);

        return openAiClient.GetChatClient(config.ModelId).AsIChatClient();
    }
}
