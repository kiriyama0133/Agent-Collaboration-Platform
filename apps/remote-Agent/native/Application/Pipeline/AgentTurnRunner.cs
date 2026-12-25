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
/// Agent 回合顶层编排器（严格遵循依赖倒置原则，仅依赖抽象接口）：
/// - 上下文裁切：<see cref="IContextWindowTrimmer"/>（默认实现在 Infrastructure，具体工作流可重载）
/// - Token 估算：<see cref="ITokenEstimator"/>（默认实现在 Infrastructure）
/// - 模式编排：<see cref="IAgentWorkflowStrategy"/>（按 mode 动态分派，零硬编码分支）
/// </summary>
public sealed class AgentTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IEnumerable<IAgentTool> serverTools,
    IClientToolBroker clientToolBroker,
    IContextWindowTrimmer defaultContextTrimmer,
    ITokenEstimator tokenEstimator,
    IEnumerable<IAgentWorkflowStrategy> workflowStrategies,
    Func<AgentBuilder, IAgentRunner> agentRunnerFactory,
    Func<ChannelWriter<ChatStreamEvent>, IChatEventPublisher> eventPublisherFactory,
    ILogger<AgentTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;

    private readonly AgentAgentFactory _agentFactory = new(
        serverTools.ToList(),
        clientToolBroker,
        mcpTools,
        defaultContextTrimmer,
        tokenEstimator,
        logger);
    private readonly AgentTurnPersister _persister = new(store, logger);
    private readonly Dictionary<string, IAgentWorkflowStrategy> _workflows = BuildWorkflowMap(workflowStrategies);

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
        var waiters = new AgentWorkflowWaiters(registerPlanWaiter, registerStudyWaiter, registerInterviewWaiter);
        var producer = ProduceAsync(
            turn,
            connectionId,
            requestedMaxRounds,
            requestedMaxContextTokens,
            normalizedMode,
            waiters,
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
        AgentWorkflowWaiters waiters,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var (rawClient, model, state) = InitializeTurn(requestedMaxRounds, requestedMaxContextTokens);
            var capabilities = await _agentFactory.ResolveCapabilitiesAsync(connectionId, turn.ProjectId, cancellationToken);
            var strategy = ResolveStrategy(normalizedMode);
            var activeTrimmer = strategy.ContextTrimmer ?? defaultContextTrimmer;
            var trimmed = activeTrimmer.Trim(AgentMessageFactory.BuildMessages(turn.Messages), state.InputTokenBudget);

            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, state.InputTokenBudget, trimmed.DroppedMessages),
                cancellationToken);

            ChatClientAgent BuildAgent(
                string name,
                string? instructions,
                IReadOnlyList<IAgentTool> tools,
                int rounds,
                IContextWindowTrimmer? contextTrimmerOverride = null)
                => _agentFactory.CreateAgent(
                    name,
                    instructions,
                    rawClient,
                    tools,
                    rounds,
                    state,
                    writer,
                    contextTrimmerOverride ?? activeTrimmer);

            var agentRunner = agentRunnerFactory(BuildAgent);
            var eventPublisher = eventPublisherFactory(writer);

            var workflowContext = new AgentWorkflowContext(
                Turn: turn,
                BaseMessages: trimmed.Messages,
                Tools: capabilities.Tools,
                McpServerInstructions: capabilities.McpServerInstructions,
                State: state,
                AgentRunner: agentRunner,
                EventPublisher: eventPublisher,
                Waiters: waiters);

            var stopwatch = Stopwatch.StartNew();
            await strategy.ExecuteAsync(workflowContext, cancellationToken);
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

    private IAgentWorkflowStrategy ResolveStrategy(string normalizedMode)
    {
        if (_workflows.TryGetValue(normalizedMode, out var matched))
        {
            return matched;
        }

        if (_workflows.TryGetValue("agent", out var fallback))
        {
            return fallback;
        }

        return new DirectAgentWorkflowStrategy();
    }

    private static Dictionary<string, IAgentWorkflowStrategy> BuildWorkflowMap(IEnumerable<IAgentWorkflowStrategy> strategies)
    {
        var map = new Dictionary<string, IAgentWorkflowStrategy>(StringComparer.OrdinalIgnoreCase);
        foreach (var strategy in strategies)
        {
            if (!string.IsNullOrWhiteSpace(strategy.Mode))
            {
                map[strategy.Mode.Trim()] = strategy;
            }
        }
        return map;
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
}
