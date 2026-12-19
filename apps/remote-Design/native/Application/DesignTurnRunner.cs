using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Application;

public interface IAiClientProvider
{
    IChatClient CreateClient(AiConfig config);
    ProviderAdapter ResolveAdapter(string? endpoint, string? modelId);
}

/// <summary>
/// OpenPencil 画布回合顶层编排器（仅负责生命周期协调，其余职责已按单一职责拆出）：
/// - 状态容器：<see cref="DesignTurnState"/>
/// - 消息组装：<see cref="DesignMessageFactory"/>
/// - 中间件管道：<see cref="DesignContextPreparationMiddleware"/> / <see cref="DesignStreamTelemetryMiddleware"/>
/// - 工具适配与并行熔断：<see cref="DesignToolAdapters"/>
/// - Agent 装配：<see cref="DesignAgentFactory"/>
/// - Plan 审批工作流：<see cref="DesignPlanWorkflow"/>
/// - 落库与收尾通知：<see cref="DesignTurnPersister"/>
/// </summary>
public sealed class DesignTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IClientToolBroker clientToolBroker,
    ILogger<DesignTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;

    private readonly DesignAgentFactory _agentFactory = new(clientToolBroker, mcpTools, logger);
    private readonly DesignTurnPersister _persister = new(store, logger);

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedDesignTurn turn,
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
        PreparedDesignTurn turn,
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
            var (rawClient, model, state) = InitializeTurn(requestedMaxRounds, requestedMaxContextTokens);
            var (canvasTools, mcpFunctions) = await _agentFactory.ResolveToolsAsync(connectionId, turn.CanvasId, cancellationToken);
            var trimmed = DesignContextWindow.Trim(DesignMessageFactory.BuildMessages(turn.Messages), state.InputTokenBudget);

            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, state.InputTokenBudget, trimmed.DroppedMessages),
                cancellationToken);

            ChatClientAgent BuildAgent(string name, string? instructions, IReadOnlyList<IClientTool> tools, int rounds)
                => _agentFactory.CreateAgent(name, instructions, rawClient, tools, mcpFunctions, rounds, state, writer);

            var stopwatch = Stopwatch.StartNew();
            if (isPlanMode)
            {
                await DesignPlanWorkflow.ExecuteAsync(
                    BuildAgent, trimmed.Messages, canvasTools, state, registerPlanWaiter, writer, cancellationToken);
            }
            else
            {
                await StreamDirectTurnAsync(BuildAgent, trimmed.Messages, canvasTools, state, writer, cancellationToken);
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

    private (IChatClient RawClient, string Model, DesignTurnState State) InitializeTurn(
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

        return (rawClient, config.ModelId, new DesignTurnState(adapter, effectiveBudget, maxRounds));
    }

    private static async Task StreamDirectTurnAsync(
        Func<string, string?, IReadOnlyList<IClientTool>, int, ChatClientAgent> buildAgent,
        List<ChatMessage> messages,
        IReadOnlyList<IClientTool> canvasTools,
        DesignTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var agent = buildAgent("MafDesignAgent", null, canvasTools, state.MaxRounds);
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
