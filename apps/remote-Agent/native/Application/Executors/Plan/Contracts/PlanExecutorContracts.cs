using Maf.Agent.Application.Abstractions.Workflows;

namespace Maf.Agent.Application.Executors.Plan.Contracts;

public sealed record BuildPlanInput(
    IReadOnlyList<TurnMessage> BaseMessages,
    int MaxRounds,
    Func<string, bool>? ToolFilter = null) : IInputType;

public sealed record BuildPlanOutput(
    PlanProposalDto Proposal) : IOutputType;

public sealed record ExecutePlanInput(
    PlanDecisionDto Decision,
    IReadOnlyList<TurnMessage> BaseMessages,
    int MaxRounds,
    string? McpServerInstructions,
    PlanProposalDto? ExplicitPlan = null) : IInputType;

public sealed record ExecutePlanOutput(
    bool Approved,
    string OutputText) : IOutputType;
