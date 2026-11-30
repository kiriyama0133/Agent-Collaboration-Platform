using MafService.Contracts.Search;

namespace MafService.Application.Services;

// 搜索服务配置的持有接口，与 IAiProviderSettings 同构：只存配置，不持有 HttpClient
public interface ISearchProviderSettings
{
    SearchProviderConfig Current { get; }

    void Update(SearchProviderConfig config);
}
