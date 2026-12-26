using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Instructions;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Study 总结与迁移执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，Input 不含回调委托。</summary>
public sealed class SynthesizeExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<SynthesizeInput, SynthesizeOutput>
{
    public async ValueTask<SynthesizeOutput> ExecuteAsync(
        SynthesizeInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var instructions = StudyInstructions.BuildSynthesis(
            input.CompletedState,
            input.ExtraFeedback,
            input.McpServerInstructions);

        var output = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafStudySynthesisAgent", instructions, input.BaseMessages, input.MaxRounds, input.ToolFilter),
            cancellationToken))
        {
            output.Append(update.TextDelta);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        return new SynthesizeOutput(output.ToString());
    }
}
