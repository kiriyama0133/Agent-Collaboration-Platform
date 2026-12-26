using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 定向提示执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，Input 不含回调委托。</summary>
public sealed class GiveInterviewHintExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<GiveInterviewHintInput, GiveInterviewHintOutput>
{
    public async ValueTask<GiveInterviewHintOutput> ExecuteAsync(
        GiveInterviewHintInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var instructions = InterviewInstructions.BuildHint(input.Question, input.TotalCount, input.McpServerInstructions);
        var rounds = Math.Min(3, Math.Max(1, input.MaxRounds));
        var output = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewHintAgent", instructions, input.CurrentQuestionMessages, rounds),
            cancellationToken))
        {
            var clean = ToolMarkupSanitizer.StripLeakedToolMarkupChunk(update.TextDelta);
            if (string.IsNullOrEmpty(clean)) continue;
            output.Append(clean);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(clean), cancellationToken);
        }

        return new GiveInterviewHintOutput(output.ToString());
    }
}
