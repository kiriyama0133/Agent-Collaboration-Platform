using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application;

public interface IAiClientProvider
{
    IChatClient CreateClient(AiConfig config);
    ProviderAdapter ResolveAdapter(string? endpoint, string? modelId);
}

/// <summary>
/// 基于 Microsoft Agent Framework (<see cref="ChatClientAgent"/>) 的 Agent 回合执行器（顶层编排层）：
/// - 工具适配见 <see cref="AgentToolAdapters"/>（支持并行工具调用 <c>AllowConcurrentInvocation = true</c>）；
/// - Plan 工作流见 <see cref="AgentPlanWorkflow"/>；
/// - 流式管道与状态见 <see cref="AgentTurnPipeline"/>（<see cref="AgentTurnState"/> / <see cref="AgentStreamingMiddleware"/>）。
/// </summary>
public sealed class AgentTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IEnumerable<IAgentTool> serverTools,
    IClientToolBroker clientToolBroker,
    ILogger<AgentTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;

    private readonly IReadOnlyList<IAgentTool> _serverTools = serverTools.ToList();

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedAgentTurn turn,
        string connectionId,
        int? requestedMaxRounds = null,
        string? mode = null,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int? requestedMaxContextTokens = null)
    {
        var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        var isPlanMode = string.Equals(mode, "plan", StringComparison.OrdinalIgnoreCase);
        var producer = ProduceAsync(
            turn,
            connectionId,
            requestedMaxRounds,
            requestedMaxContextTokens,
            isPlanMode,
            registerPlanWaiter,
            channel.Writer,
            cancellationToken);

        await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return evt;
        }

        await producer;
    }

    private async Task ProduceAsync(
        PreparedAgentTurn turn,
        string connectionId,
        int? requestedMaxRounds,
        int? requestedMaxContextTokens,
        bool isPlanMode,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var maxRounds = requestedMaxRounds is > 0
                ? Math.Min(requestedMaxRounds.Value, MaxRoundsCeiling)
                : DefaultMaxRounds;

            var config = aiSettings.Current;
            var rawClient = clientProvider.CreateClient(config);
            var model = config.ModelId;
            var adapter = clientProvider.ResolveAdapter(config.Endpoint, model);
            var effectiveBudget = requestedMaxContextTokens is > 0
                ? requestedMaxContextTokens
                : adapter.InputTokenBudget is > 0
                    ? adapter.InputTokenBudget
                    : null;
            var state = new AgentTurnState(adapter, effectiveBudget, maxRounds);

            var mcpFunctions = mcpTools is not null
                ? await mcpTools.ResolveToolsAsync(cancellationToken)
                : [];
            var activeTools = _serverTools
                .Where(t => t.IsAvailable)
                .Concat(mcpFunctions.Select(fn => (IAgentTool)new McpFunctionAgentTool(fn)))
                .Concat(clientToolBroker.Resolve(connectionId, turn.ProjectId))
                .ToList();

            var trimmed = AgentContextWindow.Trim(AgentMessageFactory.BuildMessages(turn.Messages), effectiveBudget);
            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, effectiveBudget, trimmed.DroppedMessages),
                cancellationToken);

            ChatClientAgent BuildAgent(string name, string? instructions, IReadOnlyList<IAgentTool> tools, int rounds)
                => CreateChatClientAgent(name, instructions, rawClient, tools, rounds, state, writer);

            var stopwatch = Stopwatch.StartNew();

            if (isPlanMode)
            {
                await AgentPlanWorkflow.ExecuteAsync(
                    BuildAgent,
                    trimmed.Messages,
                    activeTools,
                    state,
                    registerPlanWaiter,
                    writer,
                    cancellationToken);
            }
            else
            {
                var agent = BuildAgent("MafWorkspaceAgent", instructions: null, activeTools, maxRounds);
                await foreach (var update in agent.RunStreamingAsync(trimmed.Messages, cancellationToken: cancellationToken))
                {
                    if (!string.IsNullOrEmpty(update.Text))
                    {
                        state.Answer.Append(update.Text);
                        await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
                    }
                }
            }

            stopwatch.Stop();
            if (!state.AbortedWithError)
            {
                await writer.WriteAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
            var persistError = await TryPersistAsync(new AgentTurnPersistRecord(
                turn.ConversationId,
                turn.ProjectId,
                model,
                question?.Text ?? string.Empty,
                state.Answer.ToString(),
                state.SnapshotSteps(),
                state.GetTotalUsageOrNull(),
                question?.Attachments), cancellationToken);

            if (persistError is not null)
            {
                await writer.WriteAsync(ChatStreamEvents.Error("database_error", persistError), cancellationToken);
            }
            else
            {
                await writer.WriteAsync(ChatStreamEvents.ConversationsChanged(), cancellationToken);
            }
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private ChatClientAgent CreateChatClientAgent(
        string agentName,
        string? instructions,
        IChatClient rawClient,
        IReadOnlyList<IAgentTool> tools,
        int maxRounds,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer)
    {
        var wrappedTools = AgentToolAdapters.WrapAll(tools, state, writer, logger);
        var streamMiddleware = new AgentStreamingMiddleware(rawClient, state, writer);
        var pipelineClient = new ChatClientBuilder(streamMiddleware)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = maxRounds;
                fic.AllowConcurrentInvocation = true;
            })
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

    private async Task<string?> TryPersistAsync(AgentTurnPersistRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist agent turn for {ConversationId}", record.ConversationId);
            return "回复已生成，但写入本地数据库失败";
        }
    }

    private sealed class McpFunctionAgentTool(AIFunction function) : IAgentTool
    {
        public AITool Definition => function;
    }
}
