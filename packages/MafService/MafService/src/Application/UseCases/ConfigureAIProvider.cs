using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Interfaces;
using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// UseCase for dynamically configuring the OpenAI-compatible client (BaseUrl, ApiKey, ModelId)
/// via <see cref="IAPIProviderFactory"/>. Changes apply to every subsequent chat turn.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class ConfigureAIProvider(
    IDynamicChatClient dynamicChatClient,
    IOutputPort outputHandler)
    : IUseCase<ConfigureAIProviderInput>, IConsumer<ConfigureAIProviderInput>
{
    private readonly IDynamicChatClient _dynamicChatClient = dynamicChatClient ?? throw new ArgumentNullException(nameof(dynamicChatClient));
    private readonly IOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<ConfigureAIProviderInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public Task ExecuteAsync(ConfigureAIProviderInput input, CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            _outputHandler.Error("Input is null.");
            return Task.CompletedTask;
        }

        var config = new CustomOpenAIConfig
        {
            Endpoint = input.Endpoint,
            ApiKey = input.ApiKey,
            ModelId = input.ModelId,
            NetworkTimeout = input.NetworkTimeout
        };

        _dynamicChatClient.UpdateConfig(config);

        var output = new ConfigureAIProviderOutput(
            config.Endpoint,
            config.ModelId,
            "maf-assistant",
            DateTime.UtcNow);

        _outputHandler.Standard(output);
        return Task.CompletedTask;
    }
}
