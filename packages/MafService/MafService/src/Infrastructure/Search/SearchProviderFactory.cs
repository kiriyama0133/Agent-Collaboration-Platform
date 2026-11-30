using MafService.Application.Exceptions;
using MafService.Application.Search;
using MafService.Application.Services;
using MafService.Contracts.Search;

namespace MafService.Infrastructure.Search;

public sealed class SearchProviderFactory(ISearchProviderSettings settings) : ISearchProviderFactory
{
    // 检索是低频短请求，一条连接池够用；15 秒还没回，对一次对话来说已经失去意义
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private readonly ISearchProviderSettings _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public ISearchProvider Create()
    {
        var config = _settings.Current;
        SearchProviderGuard.EnsureUsable(config);

        return config.ProviderId.ToLowerInvariant() switch
        {
            SearchProviderConfig.DeepSeek => new DeepSeekSearchProvider(Http, config),
            SearchProviderConfig.Bocha => new BochaSearchProvider(Http, config),
            _ => throw new InputValidationException($"不支持的搜索服务商：{config.ProviderId}")
        };
    }
}
