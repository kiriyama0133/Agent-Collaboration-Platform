namespace MafService.Application.Search;

// 按当前配置产出一个已绑定 Key 的检索实现；未配置时抛业务异常
public interface ISearchProviderFactory
{
    ISearchProvider Create();
}
