namespace MafService.WebApi.Hubs;

// 模型配置的对外契约（不回传 ApiKey）
public sealed record AiProviderConfigDto(
    string Endpoint,
    string ModelId,
    string AgentName,
    DateTime ConfiguredAtUtc);
