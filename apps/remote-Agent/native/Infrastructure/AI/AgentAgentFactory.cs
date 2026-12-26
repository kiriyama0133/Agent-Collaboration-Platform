using Maf.Agent.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Infrastructure;

internal sealed record ResolvedAgentCapabilities(
    List<IAgentTool> Tools,
    string? McpServerInstructions);

/// <summary>
/// 负责解析本轮可用工具、透传 MCP 协议原生 ServerInstructions，并装配中间件管道创建 <see cref="ChatClientAgent"/>。
/// </summary>
internal sealed class AgentAgentFactory(
    IReadOnlyList<IAgentTool> serverTools,
    IClientToolBroker clientToolBroker,
    IMcpToolProvider? mcpTools,
    IChatMessageContextTrimmer defaultContextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger logger)
{
    public async Task<ResolvedAgentCapabilities> ResolveCapabilitiesAsync(
        string connectionId,
        string? projectId,
        CancellationToken cancellationToken)
    {
        var mcpFunctions = mcpTools is not null
            ? await mcpTools.ResolveToolsAsync(cancellationToken)
            : [];
        var mcpGuidance = mcpTools?.GetActiveServerInstructions() ?? [];

        var tools = serverTools
            .Where(t => t.IsAvailable)
            .Concat(mcpFunctions.Select(fn => (IAgentTool)new McpFunctionAgentTool(fn)))
            .Concat(clientToolBroker.Resolve(connectionId, projectId))
            .ToList();

        return new ResolvedAgentCapabilities(tools, FormatServerInstructions(mcpGuidance));
    }

    public ChatClientAgent CreateAgent(
        string agentName,
        string? instructions,
        IChatClient rawClient,
        IReadOnlyList<IAgentTool> tools,
        int maxRounds,
        AgentTurnState state,
        IChatEventPublisher eventPublisher,
        IChatMessageContextTrimmer? contextTrimmerOverride = null)
    {
        var activeTrimmer = contextTrimmerOverride ?? defaultContextTrimmer;
        var wrappedTools = AgentToolAdapters.WrapAll(tools, state, eventPublisher, logger);
        // ChatClientBuilder 按“外 → 内”顺序注册：FunctionInvocation → ContextPreparation（短路/裁剪/预算）→ StreamTelemetry → RawClient
        var pipelineClient = new ChatClientBuilder(rawClient)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = maxRounds;
                fic.AllowConcurrentInvocation = true;
            })
            .Use(inner => new AgentContextPreparationMiddleware(inner, state, activeTrimmer, tokenEstimator, eventPublisher))
            .Use(inner => new AgentStreamTelemetryMiddleware(inner, state, eventPublisher))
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

    private static string? FormatServerInstructions(IReadOnlyList<McpServerGuidance> guidance)
    {
        if (guidance.Count == 0) return null;
        return string.Join("\n\n", guidance.Select(g => $"[MCP: {g.ServerName}]\n{g.Instructions.Trim()}"));
    }

    private sealed class McpFunctionAgentTool(AIFunction function) : IAgentTool
    {
        public AITool Definition => function;
    }
}
