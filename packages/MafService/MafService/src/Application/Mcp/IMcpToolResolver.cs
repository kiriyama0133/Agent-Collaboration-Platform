using MafService.Application.Agent;

namespace MafService.Application.Mcp;

/// <summary>
/// Application 层面向 Agent 的统一 MCP 工具解析接口：
/// 底层 runner 只管拿工具调工具，不关心连接复用、内存缓存或插件 DLL 加载细节。
/// </summary>
public interface IMcpToolResolver
{
    Task<IReadOnlyList<IChatTool>> ResolveAsync(
        IReadOnlyList<McpServerConfigDto>? configs,
        CancellationToken cancellationToken = default);
}
