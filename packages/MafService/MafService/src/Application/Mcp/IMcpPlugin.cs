using MafService.Application.Agent;

namespace MafService.Application.Mcp;

/// <summary>
/// 外部 MCP 插件扩展契约：编译为独立 DLL 放入 <c>plugins/mcp</c> 目录后，
/// MafService 启动时自动扫描加载。
/// </summary>
public interface IMcpPlugin
{
    McpPluginDescriptor Descriptor { get; }

    bool CanHandle(McpServerConfigDto config);

    Task<IReadOnlyList<IChatTool>> CreateToolsAsync(
        McpServerConfigDto config,
        CancellationToken cancellationToken = default);
}
