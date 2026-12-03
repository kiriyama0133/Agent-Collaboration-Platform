namespace MafService.Application.Mcp;

/// <summary>
/// 前端随请求传入的临时 MCP 配置（不落库，生命周期等同于单次请求或内存缓存窗口）。
/// </summary>
public sealed record McpServerConfigDto(
    string Name,
    string TransportType,
    string EndpointOrCommand,
    Dictionary<string, string>? ConfigValues = null);
