using Maf.Agent.Application.Abstractions.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors.Plan.Contracts;

public sealed record BuildPlanInput(
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> ReadOnlyTools,
    int MaxRounds) : IInputType;

public sealed record BuildPlanOutput(
    PlanProposalDto Proposal) : IOutputType;

public sealed record ExecutePlanInput(
    PlanDecisionDto Decision,
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> AllTools,
    int MaxRounds,
    string? McpServerInstructions,
    PlanProposalDto? ExplicitPlan = null) : IInputType;

public sealed record ExecutePlanOutput(
    bool Approved,
    string OutputText) : IOutputType;
