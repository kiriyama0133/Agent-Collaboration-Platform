using MafService.Application.Services;
using MafService.Contracts.Search;
using Microsoft.Extensions.Configuration;

namespace MafService.Infrastructure.Search;

// 单例配置持有者。启动时允许缺 ApiKey，等用户在设置页填；能否检索由调用那一刻决定。
public sealed class SearchProviderSettings : ISearchProviderSettings
{
    private readonly Lock _lock = new();
    private SearchProviderConfig _current;

    public SearchProviderSettings(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        _current = new SearchProviderConfig
        {
            ProviderId = configuration["Search:ProviderId"] ?? SearchProviderConfig.DeepSeek,
            ApiKey = configuration["Search:ApiKey"] ?? string.Empty,
            Endpoint = configuration["Search:Endpoint"] ?? string.Empty,
            MaxResults = configuration.GetValue("Search:MaxResults", 5)
        };
    }

    public SearchProviderConfig Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public void Update(SearchProviderConfig config)
    {
        SearchProviderGuard.EnsureUsable(config);

        lock (_lock)
        {
            _current = config;
        }
    }
}
