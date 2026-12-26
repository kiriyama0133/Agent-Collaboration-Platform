using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors.Study.Contracts;

public sealed record BuildCurriculumInput(
    IReadOnlyList<TurnMessage> BaseMessages,
    int MaxRounds,
    Func<string, bool>? ToolFilter = null) : IInputType;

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
    IReadOnlyList<TurnMessage> BaseMessages,
    int MaxRounds,
    string? EvaluationFeedback,
    string? McpServerInstructions,
    Func<string, bool>? ToolFilter = null) : IInputType;

public sealed record PresentUnitOutput(
    string FullText,
    string? ExtractedQuestion) : IOutputType;

public sealed record SynthesizeInput(
    StudyStateDto CompletedState,
    IReadOnlyList<TurnMessage> BaseMessages,
    int MaxRounds,
    string? ExtraFeedback,
    string? McpServerInstructions,
    Func<string, bool>? ToolFilter = null) : IInputType;

public sealed record SynthesizeOutput(
    string SynthesisText) : IOutputType;
