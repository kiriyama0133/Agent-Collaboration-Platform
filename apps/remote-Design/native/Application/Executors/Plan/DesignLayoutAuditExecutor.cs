using System.Text;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Instructions;
using Maf.Design.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Design.Application.Executors;

/// <summary>
/// Stage 3 无状态执行器（Stitch Layout & Visual Consistency Audit）：
/// 对所有已绘制页面执行布局审计与色卡/组件一致性收尾修复。
/// </summary>
public sealed class DesignLayoutAuditExecutor(
    IDesignAgentRunner agentRunner,
    DesignPlanValidator validator,
    IChatEventPublisher eventPublisher) : IWorkflowExecutor<DesignLayoutAuditInput, DesignLayoutAuditOutput>
{
    public const int MaxAuditRounds = 10;
    private const string StageHeader = "\n\n---\n\n### 阶段 3/3 · 布局审计与视觉一致性收尾\n\n";

    public async ValueTask<DesignLayoutAuditOutput> ExecuteAsync(
        DesignLayoutAuditInput input,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxAuditRounds, Math.Max(1, input.MaxRounds));
        var auditPrompt = validator.BuildAuditStagePrompt(input.Plan, input.FoundationSummary, input.PagesSummary);
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, auditPrompt)
        };

        var output = new StringBuilder();
        var headerEmitted = false;
        await foreach (var update in agentRunner.RunStreamingAsync(
            new DesignAgentRunRequest("MafDesignAuditAgent", DesignPlanInstructions.LayoutAudit, messages, input.AllTools, rounds),
            cancellationToken))
        {
            if (string.IsNullOrEmpty(update.TextDelta)) continue;

            if (!headerEmitted)
            {
                headerEmitted = true;
                output.Append(StageHeader);
                await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(StageHeader), cancellationToken);
            }

            output.Append(update.TextDelta);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        return new DesignLayoutAuditOutput(Executed: true, AuditSummary: output.ToString());
    }
}
