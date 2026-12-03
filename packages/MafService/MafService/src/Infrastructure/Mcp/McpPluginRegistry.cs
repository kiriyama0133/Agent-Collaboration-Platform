using MafService.Application.Mcp;

namespace MafService.Infrastructure.Mcp;

public sealed class McpPluginRegistry : IMcpPluginRegistry
{
    private readonly List<IMcpPlugin> _plugins = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<IMcpPlugin> Plugins
    {
        get
        {
            lock (_lock)
            {
                return _plugins.ToList();
            }
        }
    }

    public IReadOnlyList<McpPluginDescriptor> Descriptors
    {
        get
        {
            lock (_lock)
            {
                return _plugins.Select(p => p.Descriptor).ToList();
            }
        }
    }

    public void Register(IMcpPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        lock (_lock)
        {
            var existingIndex = _plugins.FindIndex(p =>
                string.Equals(p.Descriptor.Id, plugin.Descriptor.Id, StringComparison.OrdinalIgnoreCase));

            if (existingIndex >= 0)
            {
                _plugins[existingIndex] = plugin;
            }
            else
            {
                _plugins.Add(plugin);
            }
        }
    }

    public IMcpPlugin? Match(McpServerConfigDto config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_lock)
        {
            return _plugins.FirstOrDefault(p => p.CanHandle(config));
        }
    }
}
