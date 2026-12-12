using Maf.Application.Services;
using Maf.Contracts.Search;

namespace Maf.Infrastructure.Search;

// 单例配置持有者。和 AiProviderSettings 一样，ApiKey 只活在进程内存里，由 Node 侧灌入。
public sealed class SearchProviderSettings : ISearchProviderSettings
{
    private readonly Lock _lock = new();
    private SearchProviderConfig _current = new()
    {
        ProviderId = SearchProviderConfig.DeepSeek,
        ApiKey = string.Empty,
        Endpoint = string.Empty,
        MaxResults = 5
    };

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
