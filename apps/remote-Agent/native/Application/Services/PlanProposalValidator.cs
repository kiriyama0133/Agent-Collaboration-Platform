using System.Text;

namespace Maf.Agent.Application.Services;

/// <summary>
/// Plan 模式提案校验与执行提示构造服务。
/// </summary>
public sealed class PlanProposalValidator
{
    public PlanProposalDto ValidateOrFallback(ParsedPlanDraft? draft, string sanitizedRawText)
    {
        var requestId = Guid.NewGuid().ToString("N");
        if (draft is not null && (!string.IsNullOrWhiteSpace(draft.Title) || draft.Steps.Count > 0))
        {
            var steps = draft.Steps
                .Where(s => !string.IsNullOrWhiteSpace(s.Title))
                .Select((s, idx) => new PlanStepDto(
                    string.IsNullOrWhiteSpace(s.Id) ? (idx + 1).ToString() : s.Id!,
                    s.Title!.Trim(),
                    (s.Description ?? string.Empty).Trim()))
                .ToList();

            if (steps.Count == 0)
            {
                steps.Add(new PlanStepDto("1", "按规划完成代码与配置修改", draft.Summary ?? "执行目标变更并验证结果"));
            }

            var options = draft.Options
                .Where(o => !string.IsNullOrWhiteSpace(o.Label))
                .Select((o, idx) => new PlanOptionDto(
                    string.IsNullOrWhiteSpace(o.Id) ? $"opt_{idx + 1}" : o.Id!,
                    o.Label!.Trim(),
                    (o.Description ?? string.Empty).Trim(),
                    o.Recommended))
                .ToList();

            EnsureDefaultOptions(options);

            return new PlanProposalDto(
                requestId,
                string.IsNullOrWhiteSpace(draft.Title) ? "执行计划提案" : draft.Title.Trim(),
                string.IsNullOrWhiteSpace(draft.Summary) ? "已完成工作区只读探索，确认方案后开始执行。" : draft.Summary.Trim(),
                steps,
                string.IsNullOrWhiteSpace(draft.Question) ? "请选择执行方案（或填写自定义补充要求）：" : draft.Question.Trim(),
                options);
        }

        var fallbackSummary = string.IsNullOrWhiteSpace(sanitizedRawText)
            ? "已完成工作区探索，请确认执行策略或输入补充说明。"
            : sanitizedRawText;
        var fallbackSteps = sanitizedRawText
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("- ") || l.StartsWith("* ") || (l.Length > 2 && char.IsDigit(l[0]) && l[1] is '.' or ')'))
            .Take(8)
            .Select((l, idx) => new PlanStepDto((idx + 1).ToString(), l.TrimStart('-', '*', ' ', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.', ')'), string.Empty))
            .ToList();

        if (fallbackSteps.Count == 0)
        {
            fallbackSteps.Add(new PlanStepDto("1", "按上述规划实施改动并验证", string.Empty));
        }

        var defaultOpts = new List<PlanOptionDto>();
        EnsureDefaultOptions(defaultOpts);

        return new PlanProposalDto(
            requestId,
            "执行计划确认",
            fallbackSummary.Length <= 600 ? fallbackSummary : $"{fallbackSummary[..600]}…",
            fallbackSteps,
            "请选择执行策略（也可选择自定义补充要求）：",
            defaultOpts);
    }

    public string BuildApprovedExecutionPrompt(PlanProposalDto plan, PlanDecisionDto decision)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Human-in-the-Loop Plan Approved: Entering Read/Write Execute Phase]");
        sb.AppendLine($"Plan Title: {plan.Title}");
        sb.AppendLine($"Plan Summary: {plan.Summary}");
        sb.AppendLine("Approved Steps:");
        foreach (var step in plan.Steps)
        {
            sb.AppendLine($"- [{step.Id}] {step.Title}{(string.IsNullOrWhiteSpace(step.Description) ? string.Empty : $": {step.Description}")}");
        }

        if (!string.IsNullOrWhiteSpace(decision.SelectedOptionLabel))
        {
            sb.AppendLine($"Selected Option: {decision.SelectedOptionLabel}");
        }

        if (!string.IsNullOrWhiteSpace(decision.CustomInput))
        {
            sb.AppendLine($"Additional Custom Requirements (Highest Priority, Must Strictly Follow): {decision.CustomInput.Trim()}");
        }

        sb.AppendLine("Execute the approved plan and custom requirements strictly using tools, then provide a concise summary of changes.");
        return sb.ToString();
    }

    private static void EnsureDefaultOptions(List<PlanOptionDto> options)
    {
        if (options.Count == 0)
        {
            options.Add(new PlanOptionDto("recommended", "按推荐计划完整执行", "依次完成上述全部步骤并进行校验", Recommended: true));
            options.Add(new PlanOptionDto("minimal", "仅执行核心最小改动", "优先落盘最关键的功能改动，避免非必要重构", Recommended: false));
        }
        else if (!options.Any(o => o.Recommended))
        {
            options[0] = options[0] with { Recommended = true };
        }
    }
}
