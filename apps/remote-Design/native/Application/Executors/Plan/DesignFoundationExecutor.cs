using System.Text;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Instructions;
using Maf.Design.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Design.Application.Executors;

/// <summary>
/// Stage 1 无状态执行器（Stitch Design System Foundation）：
/// 在绘制任何业务页面之前，先在专用 Design System 画板/页面上建立语义色卡、排版层级与可复用基础组件母版。
/// </summary>
public sealed class DesignFoundationExecutor(
    IDesignAgentRunner agentRunner,
    DesignPlanValidator validator,
    IChatEventPublisher eventPublisher) : IWorkflowExecutor<DesignFoundationInput, DesignFoundationOutput>
{
    private const string StageHeader = "### 阶段 1/3 · 设计系统底座（色卡、排版与基础组件）\n\n";

    public async ValueTask<DesignFoundationOutput> ExecuteAsync(
        DesignFoundationInput input,
        CancellationToken cancellationToken)
    {
        if (!input.Decision.Approved)
        {
            var cancelNote = string.IsNullOrWhiteSpace(input.Decision.CustomInput)
                ? "已根据你的选择取消本次设计计划，画布保持原状未做修改。"
                : $"已取消本次设计计划（备注：{input.Decision.CustomInput.Trim()}），画布保持原状未做修改。";
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(cancelNote), cancellationToken);
            return new DesignFoundationOutput(false, input.Plan, input.Decision, cancelNote);
        }

        var foundationPrompt = validator.BuildFoundationStagePrompt(input.Plan, input.Decision);
        var messages = new List<ChatMessage>(input.BaseMessages)
        {
            new(ChatRole.User, foundationPrompt)
        };

        var output = new StringBuilder();
        var headerEmitted = false;
        await foreach (var update in agentRunner.RunStreamingAsync(
            new DesignAgentRunRequest("MafDesignFoundationAgent", DesignPlanInstructions.Foundation, messages, input.AllTools, input.MaxRounds),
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

        return new DesignFoundationOutput(true, input.Plan, input.Decision, output.ToString());
    }
}
