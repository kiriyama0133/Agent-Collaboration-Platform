using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 开场摸底与配置提案执行器：将提案写入共享 Workflow Context 供跨 RequestPort 节点读取。</summary>
public sealed class BuildInterviewSetupExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser,
    InterviewValidator validator)
    : IWorkflowExecutor<BuildInterviewSetupInput, BuildInterviewSetupOutput>
{
    public const int MaxSetupRounds = 4;

    public async ValueTask<BuildInterviewSetupOutput> ExecuteAsync(
        BuildInterviewSetupInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxSetupRounds, Math.Max(1, input.MaxRounds));
        var rawJson = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewSetupPlanner", InterviewInstructions.SetupPlanner, input.IsolatedSetupMessages, rounds, input.ToolFilter),
            cancellationToken))
        {
            rawJson.Append(update.TextDelta);
        }

        var proposal = validator.BuildSetupProposal(parser.TryParseInterviewSetupDraft(rawJson.ToString()), input.RagAvailable);
        await context.SetStateAsync(WorkflowStateKeys.InterviewSetupProposal, proposal, cancellationToken);
        return new BuildInterviewSetupOutput(proposal);
    }
}
