using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application;

/// <summary>
/// 负责解析本轮可用工具、装配中间件管道与创建 <see cref="ChatClientAgent"/>，以及按需提供 WebMCP 指引。
/// </summary>
internal sealed class AgentAgentFactory(
    IReadOnlyList<IAgentTool> serverTools,
    IClientToolBroker clientToolBroker,
    IMcpToolProvider? mcpTools,
    ILogger logger)
{
    public async Task<List<IAgentTool>> ResolveToolsAsync(
        string connectionId,
        string? projectId,
        CancellationToken cancellationToken)
    {
        var mcpFunctions = mcpTools is not null
            ? await mcpTools.ResolveToolsAsync(cancellationToken)
            : [];

        return serverTools
            .Where(t => t.IsAvailable)
            .Concat(mcpFunctions.Select(fn => (IAgentTool)new McpFunctionAgentTool(fn)))
            .Concat(clientToolBroker.Resolve(connectionId, projectId))
            .ToList();
    }

    public ChatClientAgent CreateAgent(
        string agentName,
        string? instructions,
        IChatClient rawClient,
        IReadOnlyList<IAgentTool> tools,
        int maxRounds,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer)
    {
        var wrappedTools = AgentToolAdapters.WrapAll(tools, state, writer, logger);
        // ChatClientBuilder 按“外 → 内”顺序注册：FunctionInvocation → ContextPreparation（短路/裁剪/预算）→ StreamTelemetry → RawClient
        var pipelineClient = new ChatClientBuilder(rawClient)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = maxRounds;
                fic.AllowConcurrentInvocation = true;
            })
            .Use(inner => new AgentContextPreparationMiddleware(inner, state, writer))
            .Use(inner => new AgentStreamTelemetryMiddleware(inner, state, writer))
            .Build();

        return new ChatClientAgent(
            pipelineClient,
            new ChatClientAgentOptions
            {
                Name = agentName,
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions
                {
                    Instructions = instructions,
                    MaxOutputTokens = state.Adapter.MaxOutputTokens,
                    AllowMultipleToolCalls = true,
                    Tools = wrappedTools.Count > 0 ? wrappedTools : null
                }
            });
    }

    public static string? BuildWorkspaceInstructions(IReadOnlyList<IAgentTool> activeTools)
    {
        var toolNames = activeTools
            .Select(t => t.Definition.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var hasWebMcp = toolNames.Contains("list_webmcp_tools")
            || toolNames.Contains("execute_webmcp_tool")
            || toolNames.Contains("call_webmcp_tool")
            || toolNames.Any(n => n.EndsWith("_list_webmcp_tools", StringComparison.OrdinalIgnoreCase));
        var hasBrowserDevTools = hasWebMcp
            || toolNames.Contains("navigate_page")
            || toolNames.Contains("list_console_messages")
            || toolNames.Contains("take_snapshot");

        if (!hasBrowserDevTools) return null;

        return """
            你是具备 WebMCP 与 Chrome DevTools 能力的编码 Agent。开发、联调或排查 Web 应用时请遵循以下准则：
            1. 真实运行态验证：修改前端页面、样式、状态或接口后，优先配合终端启动/确认本地开发服务，并用 `navigate_page` / `list_pages` 打开目标页面，结合 `list_console_messages`、`list_network_requests`、`get_css_styles`、`take_snapshot` 或 `take_screenshot` 校验真实 DOM、控制台报错、接口请求与视觉布局，不要仅凭源码猜测。
            2. 优先调用页面内 WebMCP 工具：访问页面后可先调用 `list_webmcp_tools`（或 `list_3p_developer_tools`）检查目标应用是否通过 `navigator.modelContext` 暴露了结构化应用内工具；若存在，优先通过 `execute_webmcp_tool`（或 `execute_3p_developer_tool`）读取内部状态或执行确定性业务操作，效率与准确度显著高于盲点 DOM。
            """;
    }

    private sealed class McpFunctionAgentTool(AIFunction function) : IAgentTool
    {
        public AITool Definition => function;
    }
}
