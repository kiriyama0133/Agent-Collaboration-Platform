using System.Security.Cryptography;
using System.Text;
using MafService.Application.Agent;
using MafService.Application.Mcp;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MafService.Infrastructure.Mcp;

/// <summary>
/// 使用 <see cref="IMemoryCache"/> 复用已解析的 MCP Client / 工具列表：
/// MCP 配置随每次请求传入且不落库，但只要配置指纹一致，滑动窗口内直接复用已建立的工具连接，避免每轮重复握手。
/// </summary>
public sealed class CachedMcpToolResolver(
    IMcpPluginRegistry pluginRegistry,
    IMemoryCache memoryCache,
    ILogger<CachedMcpToolResolver> logger) : IMcpToolResolver
{
    private static readonly TimeSpan SlidingExpiration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AbsoluteExpiration = TimeSpan.FromMinutes(60);

    private readonly IMcpPluginRegistry _pluginRegistry = pluginRegistry ?? throw new ArgumentNullException(nameof(pluginRegistry));
    private readonly IMemoryCache _memoryCache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
    private readonly ILogger<CachedMcpToolResolver> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<IReadOnlyList<IChatTool>> ResolveAsync(
        IReadOnlyList<McpServerConfigDto>? configs,
        CancellationToken cancellationToken = default)
    {
        if (configs is null || configs.Count == 0)
        {
            return [];
        }

        var resolved = new List<IChatTool>();

        foreach (var config in configs)
        {
            if (string.IsNullOrWhiteSpace(config.Name) || string.IsNullOrWhiteSpace(config.EndpointOrCommand))
            {
                continue;
            }

            var plugin = _pluginRegistry.Match(config);
            if (plugin is null)
            {
                _logger.LogWarning(
                    "No loaded MCP plugin can handle config {Name} ({TransportType}, {Endpoint})",
                    config.Name,
                    config.TransportType,
                    config.EndpointOrCommand);
                continue;
            }

            var cacheKey = BuildCacheKey(plugin.Descriptor.Id, config);

            try
            {
                var tools = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
                {
                    entry.SlidingExpiration = SlidingExpiration;
                    entry.AbsoluteExpirationRelativeToNow = AbsoluteExpiration;
                    entry.RegisterPostEvictionCallback((_, value, _, _) =>
                    {
                        DisposeTools(value as IEnumerable<IChatTool>);
                    });

                    _logger.LogInformation(
                        "Initializing MCP tools via plugin {PluginId} for {ConfigName}",
                        plugin.Descriptor.Id,
                        config.Name);

                    return await plugin.CreateToolsAsync(config, cancellationToken);
                });

                if (tools is { Count: > 0 })
                {
                    resolved.AddRange(tools);
                }
            }
            catch (Exception ex)
            {
                // 某一个 MCP 连接失败不该阻断整轮对话，清掉坏缓存并继续
                _memoryCache.Remove(cacheKey);
                _logger.LogWarning(ex, "Failed to resolve MCP tools for {ConfigName}", config.Name);
            }
        }

        return resolved;
    }

    private static string BuildCacheKey(string pluginId, McpServerConfigDto config)
    {
        var sb = new StringBuilder();
        sb.Append(pluginId).Append('|')
            .Append(config.Name.Trim()).Append('|')
            .Append(config.TransportType.Trim().ToLowerInvariant()).Append('|')
            .Append(config.EndpointOrCommand.Trim());

        if (config.ConfigValues is { Count: > 0 })
        {
            foreach (var pair in config.ConfigValues.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                sb.Append('|').Append(pair.Key).Append('=').Append(pair.Value);
            }
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return $"mcp:tools:{Convert.ToHexString(hash)}";
    }

    private static void DisposeTools(IEnumerable<IChatTool>? tools)
    {
        if (tools is null)
        {
            return;
        }

        foreach (var tool in tools)
        {
            if (tool is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
