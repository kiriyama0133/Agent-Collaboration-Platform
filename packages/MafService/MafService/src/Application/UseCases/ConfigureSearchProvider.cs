using MafService.Application.Boundaries.ConfigureSearchProvider;
using MafService.Application.Interfaces;
using MafService.Application.Services;
using MafService.Contracts.Search;
using MafService.Domain;
using MassTransit;

namespace MafService.Application.UseCases;

// 保存搜索服务配置。下一条消息的工具调用即生效，工具本身按轮现建
public sealed class ConfigureSearchProvider(
    ISearchProviderSettings settings,
    IOutputPort outputHandler)
    : IUseCase<ConfigureSearchProviderInput>, IConsumer<ConfigureSearchProviderInput>
{
    private readonly ISearchProviderSettings _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly IOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<ConfigureSearchProviderInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public Task ExecuteAsync(ConfigureSearchProviderInput input, CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            _outputHandler.Error("Input is null.");
            return Task.CompletedTask;
        }

        // 换服务商必须重新填 Key；只是改条数 / 地址时沿用原来的，避免每次都要重敲一遍
        var current = _settings.Current;
        var apiKey = input.ApiKey.Length > 0
            ? input.ApiKey
            : string.Equals(current.ProviderId, input.ProviderId, StringComparison.OrdinalIgnoreCase)
                ? current.ApiKey
                : string.Empty;

        var config = new SearchProviderConfig
        {
            ProviderId = input.ProviderId,
            ApiKey = apiKey,
            Endpoint = input.Endpoint,
            MaxResults = input.MaxResults
        };

        // 校验异常经 mediator 会被包一层，直接落 Error 才能保住原始文案
        try
        {
            _settings.Update(config);
        }
        catch (DomainException exception)
        {
            _outputHandler.Error(exception.Message);
            return Task.CompletedTask;
        }

        _outputHandler.Standard(new ConfigureSearchProviderOutput(
            input.ProviderId,
            input.Endpoint,
            input.MaxResults,
            apiKey.Length > 0));

        return Task.CompletedTask;
    }
}
