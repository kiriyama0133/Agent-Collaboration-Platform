using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application;

/// <summary>
/// Agent 回合顶层编排器（严格遵循依赖倒置原则，零 MAF SDK 与零 AI SDK 依赖）：
/// - 运行期组装：<see cref="IAgentTurnRuntimeFactory"/>（由 Infrastructure 层构建 IChatClient / 中间件 / 工具）
/// - 上下文摘要与压缩：<see cref="ConversationContextManager"/> + <see cref="ITurnContextTrimmer"/>
/// - 模式编排：<see cref="IAgentWorkflowStrategy"/>（按 mode 动态分派，零硬编码分支）
/// - 持久化收尾：<see cref="AgentTurnPersister"/>
/// </summary>
public sealed class AgentTurnRunner(
    ISessionStore store,
    IAgentTurnRuntimeFactory runtimeFactory,
    ITurnContextTrimmer defaultContextTrimmer,
    IEnumerable<IAgentWorkflowStrategy> workflowStrategies,
    Func<ChannelWriter<ChatStreamEvent>, IChatEventPublisher> eventPublisherFactory,
    ILogger<AgentTurnRunner> logger,
    ConversationContextManager? contextManager = null)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;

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
        Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? registerInterviewWaiter = null,
        ContextOptionsDto? contextOptions = null)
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
            contextOptions,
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
        ContextOptionsDto? contextOptions,
        string normalizedMode,
        AgentWorkflowWaiters waiters,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var eventPublisher = eventPublisherFactory(writer);
            var effectiveMaxContextTokens = contextOptions?.MaxContextTokens is > 0
                ? contextOptions.MaxContextTokens
                : requestedMaxContextTokens;
            var runtime = await runtimeFactory.CreateAsync(
                turn,
                connectionId,
                requestedMaxRounds,
                effectiveMaxContextTokens,
                eventPublisher,
                cancellationToken);

            var strategy = ResolveStrategy(normalizedMode);
            var activeTrimmer = strategy.ContextTrimmer ?? defaultContextTrimmer;

            List<TurnMessage> baseMessages;
            int estimatedTokens;
            int? budgetTokens;
            int droppedMessages;

            if (contextManager is not null && strategy.ContextTrimmer is null)
            {
                var preparedCtx = await contextManager.PrepareContextAsync(
                    turn,
                    runtime.State.Adapter,
                    activeTrimmer,
                    contextOptions,
                    requestedMaxContextTokens,
                    runtime.SystemAndToolOverheadTokens,
                    cancellationToken);
                baseMessages = preparedCtx.Messages;
                estimatedTokens = preparedCtx.EstimatedTokens;
                budgetTokens = preparedCtx.EffectiveBudgetTokens;
                droppedMessages = preparedCtx.DroppedMessages;
            }
            else
            {
                var trimmed = activeTrimmer.Trim(turn.Messages, runtime.State.InputTokenBudget);
                baseMessages = trimmed.Messages;
                estimatedTokens = trimmed.EstimatedTokens;
                budgetTokens = runtime.State.InputTokenBudget;
                droppedMessages = trimmed.DroppedMessages;
            }

            await eventPublisher.PublishAsync(
                ChatStreamEvents.TurnStarted(runtime.ModelId, estimatedTokens, budgetTokens, droppedMessages),
                cancellationToken);

            var workflowContext = new AgentWorkflowContext(
                Turn: turn,
                BaseMessages: baseMessages,
                McpServerInstructions: runtime.McpServerInstructions,
                State: runtime.State,
                AgentRunner: runtime.AgentRunner,
                EventPublisher: eventPublisher,
                Waiters: waiters,
                AvailableToolNames: runtime.AvailableToolNames);

            var stopwatch = Stopwatch.StartNew();
            await strategy.ExecuteAsync(workflowContext, cancellationToken);
            stopwatch.Stop();

            if (!runtime.State.AbortedWithError)
            {
                await eventPublisher.PublishAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            await _persister.PersistAndNotifyAsync(turn, runtime.ModelId, runtime.State, writer, cancellationToken);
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
}
