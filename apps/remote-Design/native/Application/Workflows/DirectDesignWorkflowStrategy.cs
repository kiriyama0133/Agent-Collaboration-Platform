using Maf.Design.Application.Instructions;

namespace Maf.Design.Application;

/// <summary>
/// OpenPencil Direct 执行模式策略（mode = "agent"）：
/// 注入 Stitch Design-System-First 指导提示词，确保新设计同样遵循「色卡与基础组件 -> 主页面与其他页面 -> 布局审计」顺序。
/// </summary>
public sealed class DirectDesignWorkflowStrategy : IDesignWorkflowStrategy
{
    public string Mode => "agent";

    public async Task ExecuteAsync(DesignWorkflowContext context, CancellationToken cancellationToken)
    {
        await foreach (var update in context.AgentRunner.RunStreamingAsync(
            new DesignAgentRunRequest(
                "MafDesignAgent",
                DesignPlanInstructions.Direct,
                context.BaseMessages,
                context.CanvasTools,
                context.State.MaxRounds),
            cancellationToken))
        {
            context.State.AppendAnswer(update.TextDelta);
            await context.EventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }
    }
}
