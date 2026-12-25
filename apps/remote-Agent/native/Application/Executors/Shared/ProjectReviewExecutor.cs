using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Shared.Contracts;
using Maf.Agent.Application.Instructions;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors.Shared;

/// <summary>
/// 跨 Workflow 共享的无状态执行器：在回合发生代码写操作后，重新审视改动是否遵循开头设定的开发模式与架构约束，
/// 并在必要时执行克制的结构优化收尾。可同时复用于 Agent（direct）与 Plan 等多种工作流。
/// </summary>
public sealed class ProjectReviewExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<ProjectReviewInput, ProjectReviewOutput>
{
    public const int MaxReviewRounds = 8;
    private const int MaxSummaryChars = 3_000;
    private const string ReviewSectionHeader = "\n\n---\n\n### 结构与模式收尾审视\n\n";

    public async ValueTask<ProjectReviewOutput> ExecuteAsync(
        ProjectReviewInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxReviewRounds, Math.Max(1, input.MaxRounds));
        var instructions = ReviewInstructions.BuildProjectReviewer(input.McpServerInstructions);
        var reviewMessages = BuildReviewMessages(input);

        var output = new StringBuilder();
        var headerEmitted = false;

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafProjectReviewAgent", instructions, reviewMessages, input.Tools, rounds),
            cancellationToken))
        {
            if (string.IsNullOrEmpty(update.TextDelta)) continue;

            if (!headerEmitted)
            {
                headerEmitted = true;
                output.Append(ReviewSectionHeader);
                await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(ReviewSectionHeader), cancellationToken);
            }

            output.Append(update.TextDelta);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        return new ProjectReviewOutput(Executed: true, ReviewText: output.ToString());
    }

    private static List<ChatMessage> BuildReviewMessages(ProjectReviewInput input)
    {
        var filesSection = input.ModifiedFiles.Count > 0
            ? string.Join("\n", input.ModifiedFiles.Select(f => $"- {f}"))
            : "- (No explicit file paths captured; inspect the workspace changes made in this turn.)";

        var summary = string.IsNullOrWhiteSpace(input.ExecutionSummary)
            ? "(No execution summary provided.)"
            : input.ExecutionSummary.Length <= MaxSummaryChars
                ? input.ExecutionSummary.Trim()
                : $"{input.ExecutionSummary[..MaxSummaryChars].Trim()}\n…[truncated]";

        var prompt = $"""
            Original user goal and stated development constraints:
            {(string.IsNullOrWhiteSpace(input.OriginalGoal) ? "(Refer to workspace changes.)" : input.OriginalGoal.Trim())}

            Files modified during this turn:
            {filesSection}

            Summary of changes performed before review:
            {summary}

            Please review the modified files against the original goal and engineering patterns, apply any necessary targeted cleanup, and present a concise review summary.
            """;

        return [new ChatMessage(ChatRole.User, prompt)];
    }
}
