using MafService.Application.Agent;
using MafService.Application.Mcp;
using MafService.Infrastructure.Mcp;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MafService.UnitTests.Mcp;

public sealed class McpPluginTests
{
    [Fact]
    public void PluginLoader_LoadsAlibabaBailianPluginFromDll()
    {
        var pluginDir = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..",
            "WebApi", "bin", "Debug", "net10.0", "plugins", "mcp"));

        var registry = new McpPluginRegistry();
        var loadedCount = McpPluginLoader.LoadFromDirectory(registry, pluginDir);

        Assert.True(loadedCount >= 1, $"Expected at least 1 MCP plugin DLL in {pluginDir}");
        Assert.Contains(registry.Descriptors, d => d.Id == "alibaba-bailian-mcp");

        var matched = registry.Match(new McpServerConfigDto(
            "bailian",
            "sse",
            "https://dashscope.aliyuncs.com/api/v1/mcps",
            new Dictionary<string, string> { ["apiKey"] = "sk-test" }));

        Assert.NotNull(matched);
        Assert.Equal("alibaba-bailian-mcp", matched.Descriptor.Id);
    }

    [Fact]
    public async Task CachedResolver_ReusesToolsForIdenticalConfigAsync()
    {
        var plugin = new CountingMcpPlugin();
        var registry = new McpPluginRegistry();
        registry.Register(plugin);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var resolver = new CachedMcpToolResolver(registry, cache, NullLogger<CachedMcpToolResolver>.Instance);

        var config = new McpServerConfigDto(
            "demo",
            "sse",
            "https://example.com/mcp",
            new Dictionary<string, string> { ["apiKey"] = "sk-123" });

        var first = await resolver.ResolveAsync([config]);
        var second = await resolver.ResolveAsync([config]);

        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal(1, plugin.CreateCalls);
    }

    private sealed class CountingMcpPlugin : IMcpPlugin
    {
        public int CreateCalls { get; private set; }

        public McpPluginDescriptor Descriptor { get; } = new(
            "counting-plugin",
            "Counting Plugin",
            "Test plugin",
            ["sse"],
            "https://example.com/mcp",
            []);

        public bool CanHandle(McpServerConfigDto config) => config.Name == "demo";

        public Task<IReadOnlyList<IChatTool>> CreateToolsAsync(
            McpServerConfigDto config,
            CancellationToken cancellationToken = default)
        {
            CreateCalls++;
            IReadOnlyList<IChatTool> list = [new DummyTool()];
            return Task.FromResult(list);
        }
    }

    private sealed class DummyTool : IChatTool
    {
        public AITool Definition { get; } = AIFunctionFactory.Create(() => "ok", "dummy_mcp_tool");
    }
}
