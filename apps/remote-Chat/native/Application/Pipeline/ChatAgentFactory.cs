using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Chat.Application;

/// <summary>
/// 负责解析 Chat 可用工具（内置服务端工具 + Native MCP）、装配中间件管道并创建 <see cref="ChatClientAgent"/>。
/// </summary>
internal sealed class ChatAgentFactory(
    IReadOnlyList<IServerTool> serverTools,
    IMcpToolProvider? mcpTools,
    IContextWindowTrimmer contextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger logger)
{
    public const int MaxChatRounds = 12;

    public async Task<ChatClientAgent> CreateAgentAsync(
        IChatClient rawClient,
        IReadOnlyList<IClientChatTool> clientTools,
        ChatTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var mcpFunctions = mcpTools is not null
            ? await mcpTools.ResolveToolsAsync(cancellationToken)
            : [];
        var functions = serverTools
            .Where(t => t.IsAvailable)
            .Select(t => t.Definition)
            .OfType<AIFunction>()
            .Concat(mcpFunctions);

        var wrappedTools = ChatToolAdapters.WrapAll(functions, clientTools, state, writer, logger);
        // ChatClientBuilder 按“外 → 内”顺序注册：FunctionInvocation → ContextPreparation → StreamTelemetry → RawClient
        var pipelineClient = new ChatClientBuilder(rawClient)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = MaxChatRounds;
                fic.AllowConcurrentInvocation = true;
            })
            .Use(inner => new ChatContextPreparationMiddleware(inner, state, contextTrimmer, tokenEstimator, writer))
            .Use(inner => new ChatStreamTelemetryMiddleware(inner, state, writer))
            .Build();

        return new ChatClientAgent(
            pipelineClient,
            new ChatClientAgentOptions
            {
                Name = "MafChatAgent",
                Description = "Microsoft Agent Framework conversational assistant",
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions
                {
                    MaxOutputTokens = state.Adapter.MaxOutputTokens,
                    AllowMultipleToolCalls = true,
                    Tools = wrappedTools.Count > 0 ? wrappedTools : null
                }
            });
    }
}
