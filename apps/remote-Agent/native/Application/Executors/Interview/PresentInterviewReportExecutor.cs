using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 最终评估报告执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，Input 不含回调委托。</summary>
public sealed class PresentInterviewReportExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<PresentInterviewReportInput, PresentInterviewReportOutput>
{
    public async ValueTask<PresentInterviewReportOutput> ExecuteAsync(
        PresentInterviewReportInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var instructions = InterviewInstructions.BuildFinalReport(input.CompletedState, input.McpServerInstructions);
        var messages = InterviewStateRepository.BuildReportContext(input.CompletedState);
        var output = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewReporter", instructions, messages, 1, _ => false),
            cancellationToken))
        {
            var clean = ToolMarkupSanitizer.StripLeakedToolMarkupChunk(update.TextDelta);
            if (string.IsNullOrEmpty(clean)) continue;
            output.Append(clean);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(clean), cancellationToken);
        }

        return new PresentInterviewReportOutput(output.ToString());
    }
}
