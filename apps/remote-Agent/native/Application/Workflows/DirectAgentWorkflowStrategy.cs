using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Shared;
using Maf.Agent.Application.Executors.Shared.Contracts;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application;

/// <summary>
/// 默认 Agent 直接执行模式策略（mode = "agent"，纯应用层实现，零 MAF/AI SDK 依赖）：
/// 当自动检测到本回合发生代码写操作时，复用共享的 <see cref="ProjectReviewExecutor"/> 执行结构与模式收尾审视。
/// </summary>
public sealed class DirectAgentWorkflowStrategy : IAgentWorkflowStrategy
{
    public string Mode => "agent";

    public async Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken)
    {
        await foreach (var update in context.AgentRunner.RunStreamingAsync(
            new AgentRunRequest(
                "MafRemoteAgent",
                context.McpServerInstructions,
                context.BaseMessages,
                context.State.MaxRounds),
            cancellationToken))
        {
            context.State.AppendAnswer(update.TextDelta);
            await context.EventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        if (context.State.AbortedWithError) return;

        var changeSummary = CodeChangeInspector.Inspect(context.State.SnapshotSteps());
        if (!changeSummary.HasCodeChanges) return;

        context.State.ResetForNextPhase();
        context.State.AddStep(new ChatTraceStep(
            "thought",
            $"检测到代码写操作（{string.Join("、", changeSummary.WriteToolsUsed)}），启动结构与模式收尾审视…",
            null, null, null, 0, false));

        var originalGoal = context.BaseMessages.LastOrDefault(m =>
            string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Text ?? string.Empty;

        var reviewExecutor = new ProjectReviewExecutor(context.AgentRunner, context.EventPublisher);
        var reviewOutput = await reviewExecutor.ExecuteAsync(
            new ProjectReviewInput(
                OriginalGoal: originalGoal,
                ExecutionSummary: context.State.GetAnswer(),
                ModifiedFiles: changeSummary.ModifiedFiles,
                MaxRounds: context.State.MaxRounds,
                McpServerInstructions: context.McpServerInstructions),
            NoOpWorkflowExecutionContext.Instance,
            cancellationToken);

        if (!string.IsNullOrEmpty(reviewOutput.ReviewText))
        {
            context.State.AppendAnswer(reviewOutput.ReviewText);
        }
    }

    private sealed class NoOpWorkflowExecutionContext : IWorkflowExecutionContext
    {
        public static readonly NoOpWorkflowExecutionContext Instance = new();
        public ValueTask SetStateAsync<T>(string key, T value, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask<T?> GetStateAsync<T>(string key, CancellationToken cancellationToken = default) => ValueTask.FromResult<T?>(default);
    }
}
