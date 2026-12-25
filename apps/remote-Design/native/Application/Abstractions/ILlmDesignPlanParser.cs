namespace Maf.Design.Application;

public sealed record ParsedDesignPlanStepDraft(string? Id, string? Title, string? Description);
public sealed record ParsedDesignPlanOptionDraft(string? Id, string? Label, string? Description, bool Recommended);
public sealed record ParsedDesignPlanDraft(
    string? Title,
    string? Summary,
    IReadOnlyList<ParsedDesignPlanStepDraft> Steps,
    string? Question,
    IReadOnlyList<ParsedDesignPlanOptionDraft> Options);

public interface ILlmDesignPlanParser
{
    ParsedDesignPlanDraft? TryParsePlanDraft(string? rawText);
}
