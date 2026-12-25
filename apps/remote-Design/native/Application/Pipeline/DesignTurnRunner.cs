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
/// OpenPencil 画布回合顶层编排器（仅依赖抽象接口，按 mode 动态分派 <see cref="IDesignWorkflowStrategy"/>）：
/// - 上下文裁切：<see cref="IContextWindowTrimmer"/>（基础设施默认实现，具体工作流可重载）
/// - Agent 执行：<see cref="IDesignAgentRunner"/>
/// - 事件发布：<see cref="IChatEventPublisher"/>
/// </summary>
public sealed class DesignTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IClientToolBroker clientToolBroker,
    IContextWindowTrimmer defaultContextTrimmer,
    ITokenEstimator tokenEstimator,
    IEnumerable<IDesignWorkflowStrategy> workflowStrategies,
    Func<DesignAgentBuilder, IDesignAgentRunner> agentRunnerFactory,
    Func<ChannelWriter<ChatStreamEvent>, IChatEventPublisher> eventPublisherFactory,
    ILogger<DesignTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;

    private readonly DesignAgentFactory _agentFactory = new(clientToolBroker, mcpTools, defaultContextTrimmer, tokenEstimator, logger);
    private readonly DesignTurnPersister _persister = new(store, logger);
    private readonly Dictionary<string, IDesignWorkflowStrategy> _workflows = BuildWorkflowMap(workflowStrategies);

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

        var normalizedMode = (mode ?? "agent").Trim().ToLowerInvariant();
        var producer = ProduceAsync(
            turn,
            connectionId,
            requestedMaxRounds,
            requestedMaxContextTokens,
            normalizedMode,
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
        string normalizedMode,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var (rawClient, model, state) = InitializeTurn(requestedMaxRounds, requestedMaxContextTokens);
            var (canvasTools, mcpFunctions) = await _agentFactory.ResolveToolsAsync(connectionId, turn.CanvasId, cancellationToken);
            var strategy = ResolveStrategy(normalizedMode);
            var activeTrimmer = strategy.ContextTrimmer ?? defaultContextTrimmer;
            var trimmed = activeTrimmer.Trim(DesignMessageFactory.BuildMessages(turn.Messages), state.InputTokenBudget);

            var publisher = eventPublisherFactory(writer);
            await publisher.PublishAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, state.InputTokenBudget, trimmed.DroppedMessages),
                cancellationToken);

            ChatClientAgent BuildAgent(
                string name,
                string? instructions,
                IReadOnlyList<IClientTool> tools,
                int rounds,
                IContextWindowTrimmer? contextTrimmerOverride = null)
                => _agentFactory.CreateAgent(
                    name,
                    instructions,
                    rawClient,
                    tools,
                    mcpFunctions,
                    rounds,
                    state,
                    writer,
                    contextTrimmerOverride ?? activeTrimmer);

            var workflowContext = new DesignWorkflowContext(
                Turn: turn,
                BaseMessages: trimmed.Messages,
                CanvasTools: canvasTools,
                State: state,
                AgentRunner: agentRunnerFactory(BuildAgent),
                EventPublisher: publisher,
                RegisterPlanWaiter: registerPlanWaiter);

            var stopwatch = Stopwatch.StartNew();
            await strategy.ExecuteAsync(workflowContext, cancellationToken);
            stopwatch.Stop();

            if (!state.AbortedWithError)
            {
                await publisher.PublishAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            await _persister.PersistAndNotifyAsync(turn, model, state, writer, cancellationToken);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private IDesignWorkflowStrategy ResolveStrategy(string normalizedMode)
    {
        if (_workflows.TryGetValue(normalizedMode, out var matched)) return matched;
        if (_workflows.TryGetValue("agent", out var fallback)) return fallback;
        return new DirectDesignWorkflowStrategy();
    }

    private static Dictionary<string, IDesignWorkflowStrategy> BuildWorkflowMap(IEnumerable<IDesignWorkflowStrategy> strategies)
    {
        var map = new Dictionary<string, IDesignWorkflowStrategy>(StringComparer.OrdinalIgnoreCase);
        foreach (var strategy in strategies)
        {
            if (!string.IsNullOrWhiteSpace(strategy.Mode))
            {
                map[strategy.Mode.Trim()] = strategy;
            }
        }
        return map;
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
}
