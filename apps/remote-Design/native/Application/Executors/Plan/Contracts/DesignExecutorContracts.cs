using Microsoft.Extensions.AI;

namespace Maf.Design.Application.Executors.Plan.Contracts;

public sealed record BuildDesignPlanInput(
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IClientTool> ReadOnlyTools,
    int MaxRounds);

public sealed record DesignFoundationInput(
    PlanProposalDto Plan,
    PlanDecisionDto Decision,
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IClientTool> AllTools,
    int MaxRounds);

public sealed record DesignFoundationOutput(
    bool Approved,
    PlanProposalDto Plan,
    PlanDecisionDto Decision,
    string FoundationSummary);

public sealed record DesignPagesInput(
    PlanProposalDto Plan,
    PlanDecisionDto Decision,
    string FoundationSummary,
    IReadOnlyList<ChatMessage> BaseMessages,
    IReadOnlyList<IClientTool> AllTools,
    int MaxRounds);

public sealed record DesignPagesOutput(
    PlanProposalDto Plan,
    PlanDecisionDto Decision,
    string FoundationSummary,
    string PagesSummary);

public sealed record DesignLayoutAuditInput(
    PlanProposalDto Plan,
    string FoundationSummary,
    string PagesSummary,
    IReadOnlyList<IClientTool> AllTools,
    int MaxRounds);

public sealed record DesignLayoutAuditOutput(
    bool Executed,
    string AuditSummary);
