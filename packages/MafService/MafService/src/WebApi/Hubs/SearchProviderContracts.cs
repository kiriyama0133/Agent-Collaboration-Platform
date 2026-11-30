namespace MafService.WebApi.Hubs;

// 搜索配置的对外契约（不回传 ApiKey）
public sealed record SearchProviderConfigDto(
    string ProviderId,
    string Endpoint,
    int MaxResults,
    bool HasApiKey);
