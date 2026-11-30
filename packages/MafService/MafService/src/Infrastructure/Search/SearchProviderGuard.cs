using MafService.Application.Exceptions;
using MafService.Contracts.Search;

namespace MafService.Infrastructure.Search;

// 保存时和取用时走同一套判据，避免「能保存但发消息才炸」
internal static class SearchProviderGuard
{
    // 只回答「现在能不能发请求」，不重复保存期的完整校验：字段合法性在 Update 时已经拦过
    public static bool IsUsable(SearchProviderConfig? config)
        => config is not null
           && SearchProviderConfig.IsKnown(config.ProviderId)
           && !string.IsNullOrWhiteSpace(config.ApiKey);

    public static void EnsureUsable(SearchProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!SearchProviderConfig.IsKnown(config.ProviderId))
        {
            throw new InputValidationException($"不支持的搜索服务商：{config.ProviderId}");
        }

        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new SearchNotConfiguredException("尚未配置搜索服务的 API Key，请在设置 → 搜索中填写后再试");
        }

        if (config.MaxResults is < 1 or > 50)
        {
            throw new InputValidationException("搜索结果条数需在 1 到 50 之间");
        }

        if (config.Endpoint.Length > 0 && !Uri.TryCreate(config.Endpoint, UriKind.Absolute, out _))
        {
            throw new InputValidationException("搜索服务地址不是合法的 URL");
        }
    }
}
