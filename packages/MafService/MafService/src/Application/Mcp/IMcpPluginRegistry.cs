namespace MafService.Application.Mcp;

public interface IMcpPluginRegistry
{
    IReadOnlyList<IMcpPlugin> Plugins { get; }

    IReadOnlyList<McpPluginDescriptor> Descriptors { get; }

    void Register(IMcpPlugin plugin);

    IMcpPlugin? Match(McpServerConfigDto config);
}
