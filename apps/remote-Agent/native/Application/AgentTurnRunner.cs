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
/// Agent 回合顶层编排器（仅负责回合生命周期协调，所有具体机制均拆入单一职责协作者）：
/// - 状态容器：<see cref="AgentTurnState"/>
/// - 消息组装：<see cref="AgentMessageFactory"/>
/// - 中间件管道：<see cref="AgentContextPreparationMiddleware"/> / <see cref="AgentStreamTelemetryMiddleware"/>
/// - 工具适配与并行熔断：<see cref="AgentToolAdapters"/>
/// - Agent 装配与 WebMCP 指引：<see cref="AgentAgentFactory"/>
/// - Plan 审批工作流：<see cref="AgentPlanWorkflow"/>
/// - 落库与收尾通知：<see cref="AgentTurnPersister"/>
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

    private readonly AgentAgentFactory _agentFactory = new(serverTools.ToList(), clientToolBroker, mcpTools, logger);
    private readonly AgentTurnPersister _persister = new(store, logger);

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedAgentTurn turn,
        string connectionId,
        int? requestedMaxRounds = null,
        string? mode = null,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int? requestedMaxContextTokens = null,
        Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? registerStudyWaiter = null,
        Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? registerInterviewWaiter = null)
    {
        var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        var normalizedMode = (mode ?? "agent").Trim().ToLowerInvariant();
        var producer = ProduceAsync(
            turn,
            connectionId,
            requestedMaxRounds,
            requestedMaxContextTokens,
            normalizedMode,
            registerPlanWaiter,
            registerStudyWaiter,
            registerInterviewWaiter,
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
        string normalizedMode,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? registerStudyWaiter,
        Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? registerInterviewWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var (rawClient, model, state) = InitializeTurn(requestedMaxRounds, requestedMaxContextTokens);
            var capabilities = await _agentFactory.ResolveCapabilitiesAsync(connectionId, turn.ProjectId, cancellationToken);
            var trimmed = AgentContextWindow.Trim(AgentMessageFactory.BuildMessages(turn.Messages), state.InputTokenBudget);

            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, state.InputTokenBudget, trimmed.DroppedMessages),
                cancellationToken);

            ChatClientAgent BuildAgent(string name, string? instructions, IReadOnlyList<IAgentTool> tools, int rounds)
                => _agentFactory.CreateAgent(name, instructions, rawClient, tools, rounds, state, writer);

            var stopwatch = Stopwatch.StartNew();
            if (normalizedMode == "plan")
            {
                await AgentPlanWorkflow.ExecuteAsync(
                    BuildAgent, trimmed.Messages, capabilities.Tools, state, registerPlanWaiter, writer, cancellationToken, capabilities.McpServerInstructions);
            }
            else if (normalizedMode == "study")
            {
                await AgentStudyWorkflow.ExecuteAsync(
                    BuildAgent, store, turn.ConversationId, trimmed.Messages, capabilities.Tools, state, registerStudyWaiter, writer, cancellationToken, capabilities.McpServerInstructions);
            }
            else if (normalizedMode == "interview")
            {
                await AgentInterviewWorkflow.ExecuteAsync(
                    BuildAgent, store, turn.ConversationId, trimmed.Messages, capabilities.Tools, state, registerInterviewWaiter, writer, cancellationToken, capabilities.McpServerInstructions);
            }
            else
            {
                await StreamDirectTurnAsync(BuildAgent, trimmed.Messages, capabilities, state, writer, cancellationToken);
            }
            stopwatch.Stop();

            if (!state.AbortedWithError)
            {
                await writer.WriteAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            await _persister.PersistAndNotifyAsync(turn, model, state, writer, cancellationToken);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private (IChatClient RawClient, string Model, AgentTurnState State) InitializeTurn(
        int? requestedMaxRounds,
        int? requestedMaxContextTokens)
    {
        var maxRounds = requestedMaxRounds is > 0
            ? Math.Min(requestedMaxRounds.Value, MaxRoundsCeiling)
            : DefaultMaxRounds;

        var config = aiSettings.Current;
        var rawClient = clientProvider.CreateClient(config);
        var adapter = clientProvider.ResolveAdapter(config.Endpoint, config.ModelId);
        var effectiveBudget = requestedMaxContextTokens is > 0
            ? requestedMaxContextTokens
            : adapter.InputTokenBudget is > 0
                ? adapter.InputTokenBudget
                : null;

        return (rawClient, config.ModelId, new AgentTurnState(adapter, effectiveBudget, maxRounds));
    }

    private static async Task StreamDirectTurnAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> buildAgent,
        List<ChatMessage> messages,
        ResolvedAgentCapabilities capabilities,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var agent = buildAgent("MafWorkspaceAgent", capabilities.McpServerInstructions, capabilities.Tools, state.MaxRounds);
        await foreach (var update in agent.RunStreamingAsync(messages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                state.AppendAnswer(update.Text);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
            }
        }
    }
}
