using System.Text;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Instructions;
using Maf.Design.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Design.Application.Executors;

/// <summary>
/// Stage 2 无状态执行器（Stitch Pages Composition）：
/// 严格消费 Stage 1 建立的色卡与基础组件清单，先绘制主页面，再依次绘制其他页面。
/// </summary>
public sealed class DesignPagesExecutor(
    IDesignAgentRunner agentRunner,
    DesignPlanValidator validator,
    IChatEventPublisher eventPublisher) : IWorkflowExecutor<DesignPagesInput, DesignPagesOutput>
{
    private const string StageHeader = "\n\n---\n\n### 阶段 2/3 · 主页面与其余页面绘制\n\n";

    public async ValueTask<DesignPagesOutput> ExecuteAsync(
        DesignPagesInput input,
        CancellationToken cancellationToken)
    {
        var pagesPrompt = validator.BuildPagesStagePrompt(input.Plan, input.Decision, input.FoundationSummary);
        var messages = new List<ChatMessage>(input.BaseMessages)
        {
            new(ChatRole.User, pagesPrompt)
        };

        var output = new StringBuilder();
        var headerEmitted = false;
        await foreach (var update in agentRunner.RunStreamingAsync(
            new DesignAgentRunRequest("MafDesignPagesAgent", DesignPlanInstructions.Pages, messages, input.AllTools, input.MaxRounds),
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

        return new DesignPagesOutput(input.Plan, input.Decision, input.FoundationSummary, output.ToString());
    }
}
