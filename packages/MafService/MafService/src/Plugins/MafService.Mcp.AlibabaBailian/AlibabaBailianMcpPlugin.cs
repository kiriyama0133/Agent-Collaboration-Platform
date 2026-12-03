using MafService.Application.Agent;
using MafService.Application.Mcp;

namespace MafService.Mcp.AlibabaBailian;

/// <summary>
/// 阿里 One Key MCP &amp; 百炼通用工具集插件：
/// 编译为独立 DLL 放入 <c>plugins/mcp</c> 后由 MafService 启动自动发现加载。
/// </summary>
public sealed class AlibabaBailianMcpPlugin : IMcpPlugin
{
    public const string PluginId = "alibaba-bailian-mcp";
    public const string DefaultBailianEndpoint = "https://dashscope.aliyuncs.com/api/v1/mcps";

    public McpPluginDescriptor Descriptor { get; } = new(
        Id: PluginId,
        DisplayName: "阿里 One Key MCP & 百炼通用工具集",
        Description: "通过 DashScope / 阿里云百炼接入 One Key MCP 及官方通用工具集（联网搜索、高德地图、通义万相、代码解释器等），凭据随请求透传不落库。",
        SupportedTransports: ["sse", "streamable-http", "plugin"],
        DefaultEndpoint: DefaultBailianEndpoint,
        ConfigFields:
        [
            new McpPluginConfigField(
                Key: "apiKey",
                Label: "DashScope API Key",
                Required: true,
                Secret: true,
                Placeholder: "sk-xxxxxxxxxxxxxxxx"),
            new McpPluginConfigField(
                Key: "serviceId",
                Label: "MCP 服务标识 / One Key 路径",
                Required: false,
                Secret: false,
                Placeholder: "例如：WebSearch / amap-maps / one-key-default"),
            new McpPluginConfigField(
                Key: "workspaceId",
                Label: "百炼业务空间 ID（可选）",
                Required: false,
                Secret: false,
                Placeholder: "llm-xxxxxxxx"),
        ]);

    public bool CanHandle(McpServerConfigDto config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (config.ConfigValues is not null
            && config.ConfigValues.TryGetValue("pluginId", out var pluginId)
            && string.Equals(pluginId, PluginId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (config.EndpointOrCommand.Contains("dashscope.aliyuncs.com", StringComparison.OrdinalIgnoreCase)
            || config.EndpointOrCommand.Contains("bailian", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(config.Name, PluginId, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<IChatTool>> CreateToolsAsync(
        McpServerConfigDto config,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        var values = config.ConfigValues ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        values.TryGetValue("apiKey", out var apiKey);
        values.TryGetValue("serviceId", out var serviceId);
        values.TryGetValue("workspaceId", out var workspaceId);

        var endpoint = ResolveEndpoint(config.EndpointOrCommand, serviceId);
        var client = new BailianMcpClient(endpoint, apiKey, workspaceId);

        try
        {
            var remoteTools = await client.ListToolsAsync(cancellationToken);
            if (remoteTools.Count == 0)
            {
                client.Dispose();
                return [];
            }

            var prefix = SanitizePrefix(config.Name);
            var tools = new List<IChatTool>(remoteTools.Count);

            for (var i = 0; i < remoteTools.Count; i++)
            {
                var remote = remoteTools[i];
                var exposedName = $"mcp_{prefix}_{SanitizePrefix(remote.Name)}";
                tools.Add(new BailianMcpTool(
                    client,
                    exposedName,
                    remote.Name,
                    remote.Description,
                    remote.InputSchema,
                    ownsClient: i == 0));
            }

            return tools;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static string ResolveEndpoint(string baseEndpoint, string? serviceId)
    {
        var trimmed = string.IsNullOrWhiteSpace(baseEndpoint)
            ? DefaultBailianEndpoint
            : baseEndpoint.Trim().TrimEnd('/');

        if (string.IsNullOrWhiteSpace(serviceId))
        {
            return trimmed;
        }

        var cleanService = serviceId.Trim().TrimStart('/');
        return trimmed.EndsWith(cleanService, StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"{trimmed}/{cleanService}";
    }

    private static string SanitizePrefix(string raw)
    {
        var chars = raw
            .Trim()
            .Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_')
            .ToArray();

        return chars.Length > 0 ? new string(chars) : "bailian";
    }
}
