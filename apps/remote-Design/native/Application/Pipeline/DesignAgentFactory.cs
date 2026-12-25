using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Application;

/// <summary>
/// 负责解析画布与 MCP 工具、装配中间件管道并创建 <see cref="ChatClientAgent"/>。
/// </summary>
internal sealed class DesignAgentFactory(
    IClientToolBroker clientToolBroker,
    IMcpToolProvider? mcpTools,
    IContextWindowTrimmer defaultContextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger logger)
{
    public async Task<(List<IClientTool> CanvasTools, IReadOnlyList<AIFunction> McpFunctions)> ResolveToolsAsync(
        string connectionId,
        string? canvasId,
        CancellationToken cancellationToken)
    {
        var canvasTools = clientToolBroker.Resolve(connectionId, canvasId).ToList();
        var mcpFunctions = mcpTools is not null
            ? await mcpTools.ResolveToolsAsync(cancellationToken)
            : [];
        return (canvasTools, mcpFunctions);
    }

    public ChatClientAgent CreateAgent(
        string agentName,
        string? instructions,
        IChatClient rawClient,
        IReadOnlyList<IClientTool> canvasTools,
        IReadOnlyList<AIFunction> mcpFunctions,
        int maxRounds,
        DesignTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        IContextWindowTrimmer? contextTrimmerOverride = null)
    {
        var activeTrimmer = contextTrimmerOverride ?? defaultContextTrimmer;
        var wrappedTools = DesignToolAdapters.WrapAll(canvasTools, mcpFunctions, state, writer, logger);
        // ChatClientBuilder 按“外 → 内”顺序注册：FunctionInvocation → ContextPreparation（短路/裁剪/预算）→ StreamTelemetry → RawClient
        var pipelineClient = new ChatClientBuilder(rawClient)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = maxRounds;
                fic.AllowConcurrentInvocation = true;
            })
            .Use(inner => new DesignContextPreparationMiddleware(inner, state, activeTrimmer, tokenEstimator, writer))
            .Use(inner => new DesignStreamTelemetryMiddleware(inner, state, writer))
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
}
