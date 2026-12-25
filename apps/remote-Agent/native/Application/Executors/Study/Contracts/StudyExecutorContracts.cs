using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors.Study.Contracts;

public sealed record BuildCurriculumInput(
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> StudyTools,
    int MaxRounds) : IInputType;

public sealed record BuildCurriculumOutput(
    StudyPlanProposalDto Proposal) : IOutputType;

public sealed record ApplyStudyDecisionInput(
    StudyPlanDecisionDto Decision,
    StudyPlanProposalDto? ExplicitProposal = null) : IInputType;

public sealed record ApplyStudyDecisionOutput(
    bool Approved,
    StudyStateDto? InitialState,
    string? CancelMessage) : IOutputType;

public sealed record EvaluateUnderstandingInput(
    StudyStateDto StudyState,
    StudyUnitDto? CurrentUnit,
    string LearnerInput) : IInputType;

public sealed record EvaluateUnderstandingOutput(
    StudyEvaluationResult Evaluation) : IOutputType;

public sealed record PresentUnitInput(
    StudyStateDto StudyState,
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> StudyTools,
    int MaxRounds,
    string? EvaluationFeedback,
    string? McpServerInstructions) : IInputType;

public sealed record PresentUnitOutput(
    string FullText,
    string? ExtractedQuestion) : IOutputType;

public sealed record SynthesizeInput(
    StudyStateDto CompletedState,
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> StudyTools,
    int MaxRounds,
    string? ExtraFeedback,
    string? McpServerInstructions) : IInputType;

public sealed record SynthesizeOutput(
    string SynthesisText) : IOutputType;
