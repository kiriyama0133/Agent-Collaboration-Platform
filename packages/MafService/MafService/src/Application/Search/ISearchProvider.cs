namespace MafService.Application.Search;

// 一个搜索服务商。更换服务商只影响实现，工具与用例都只认这个接口
public interface ISearchProvider
{
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken = default);
}
