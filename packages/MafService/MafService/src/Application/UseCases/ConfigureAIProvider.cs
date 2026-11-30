using MafService.Application.Boundaries.ConfigureAIProvider;
using MafService.Application.Interfaces;
using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using MafService.Domain;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// UseCase for updating the active OpenAI-compatible settings (BaseUrl, ApiKey, ModelId).
/// Changes apply to every subsequent chat turn; the client itself is built per turn.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class ConfigureAIProvider(
    IAiProviderSettings providerSettings,
    IOutputPort outputHandler)
    : IUseCase<ConfigureAIProviderInput>, IConsumer<ConfigureAIProviderInput>
{
    private readonly IAiProviderSettings _providerSettings = providerSettings ?? throw new ArgumentNullException(nameof(providerSettings));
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

        // 配置不合法就直接把原因带回去：经过 mediator 后异常会被包一层，客户端读不到原始文案
        try
        {
            _providerSettings.Update(config);
        }
        catch (DomainException exception)
        {
            _outputHandler.Error(exception.Message);
            return Task.CompletedTask;
        }

        var output = new ConfigureAIProviderOutput(
            config.Endpoint,
            config.ModelId,
            "maf-assistant",
            DateTime.UtcNow);

        _outputHandler.Standard(output);
        return Task.CompletedTask;
    }
}
