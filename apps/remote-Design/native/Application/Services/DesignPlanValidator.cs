using System.Text;

namespace Maf.Design.Application.Services;

public sealed class DesignPlanValidator
{
    private const int MaxHandoffChars = 3_000;

    public PlanProposalDto ValidateOrFallback(ParsedDesignPlanDraft? draft, string? rawText)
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
                steps.AddRange(CreateDefaultStitchSteps(draft.Summary));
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
                string.IsNullOrWhiteSpace(draft.Title) ? "画布设计方案规划" : draft.Title.Trim(),
                string.IsNullOrWhiteSpace(draft.Summary) ? "已完成画布结构与风格规范只读探查，将按「色卡与基础组件 -> 主页面与其他页面 -> 布局审计」三阶段绘制。" : draft.Summary.Trim(),
                steps,
                string.IsNullOrWhiteSpace(draft.Question) ? "请选择视觉风格或结构方案（也可补充自定义设计要求）：" : draft.Question.Trim(),
                options);
        }

        var fallbackSummary = string.IsNullOrWhiteSpace(rawText)
            ? "已完成画布探索，将按 Stitch 设计系统优先流程（色卡/基础组件 → 主页面与其他页面 → 布局审计）执行绘制。"
            : rawText.Trim();
        var defaultOpts = new List<PlanOptionDto>();
        EnsureDefaultOptions(defaultOpts);

        return new PlanProposalDto(
            requestId,
            "画布设计计划确认",
            fallbackSummary.Length <= 600 ? fallbackSummary : $"{fallbackSummary[..600]}…",
            CreateDefaultStitchSteps(null),
            "请选择视觉方案（也可补充自定义设计指令）：",
            defaultOpts);
    }

    public string BuildFoundationStagePrompt(PlanProposalDto plan, PlanDecisionDto decision)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Stitch Workflow Stage 1/3 — Design System Foundation]");
        AppendPlanHeader(sb, plan, decision);
        sb.AppendLine();
        sb.AppendLine("Action required in Stage 1:");
        sb.AppendLine("1. Create or switch to a dedicated 'Design System' page/artboard.");
        sb.AppendLine("2. Draw the semantic Color Swatches board with hex labels and the Typography/Radius/Spacing scale.");
        sb.AppendLine("3. Draw and register the core reusable Base Components (buttons, inputs, badges, cards, nav items, etc.) as components.");
        sb.AppendLine("4. Stop after finishing the Design System foundation and list the exact hex palette and component IDs for Stage 2. Do NOT draw full product screens yet.");
        return sb.ToString();
    }

    public string BuildPagesStagePrompt(PlanProposalDto plan, PlanDecisionDto decision, string foundationSummary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Stitch Workflow Stage 2/3 — Primary Page & Additional Pages]");
        AppendPlanHeader(sb, plan, decision);
        sb.AppendLine();
        sb.AppendLine("Design System Foundation established in Stage 1 (strictly reuse these colors, typography, and component IDs):");
        sb.AppendLine(ClipHandoff(foundationSummary));
        sb.AppendLine();
        sb.AppendLine("Action required in Stage 2:");
        sb.AppendLine("1. Create and draw the Primary Page first, then create and draw all Additional/Secondary Pages from the plan.");
        sb.AppendLine("2. Instantiate Stage 1 base components wherever possible and strictly match Stage 1 hex colors and typography.");
        sb.AppendLine("3. Summarize all created pages and top-level frame IDs for Stage 3 layout audit.");
        return sb.ToString();
    }

    public string BuildAuditStagePrompt(PlanProposalDto plan, string foundationSummary, string pagesSummary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Stitch Workflow Stage 3/3 — Layout Audit & Visual Consistency Polish]");
        sb.AppendLine($"Design Title: {plan.Title}");
        sb.AppendLine();
        sb.AppendLine("Stage 1 Design System Summary:");
        sb.AppendLine(ClipHandoff(foundationSummary));
        sb.AppendLine();
        sb.AppendLine("Stage 2 Created Pages Summary:");
        sb.AppendLine(ClipHandoff(pagesSummary));
        sb.AppendLine();
        sb.AppendLine("Action required in Stage 3:");
        sb.AppendLine("Run layout audit tools across the created pages, fix any clipping, overlapping, alignment, or palette inconsistencies, and present a concise final design delivery report.");
        return sb.ToString();
    }

    private static void AppendPlanHeader(StringBuilder sb, PlanProposalDto plan, PlanDecisionDto decision)
    {
        sb.AppendLine($"Design Title: {plan.Title}");
        sb.AppendLine($"Design Summary: {plan.Summary}");
        sb.AppendLine("Approved Plan Steps:");
        foreach (var step in plan.Steps)
        {
            sb.AppendLine($"- [{step.Id}] {step.Title}{(string.IsNullOrWhiteSpace(step.Description) ? string.Empty : $": {step.Description}")}");
        }

        if (!string.IsNullOrWhiteSpace(decision.SelectedOptionLabel))
        {
            sb.AppendLine($"Selected Visual Direction: {decision.SelectedOptionLabel}");
        }

        if (!string.IsNullOrWhiteSpace(decision.CustomInput))
        {
            sb.AppendLine($"Additional Custom Design Requirements (Highest Priority): {decision.CustomInput.Trim()}");
        }
    }

    private static string ClipHandoff(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "(No summary recorded.)";
        var trimmed = text.Trim();
        return trimmed.Length <= MaxHandoffChars ? trimmed : $"{trimmed[..MaxHandoffChars]}\n…[truncated]";
    }

    private static List<PlanStepDto> CreateDefaultStitchSteps(string? summary) =>
    [
        new("1", "阶段 1：建立色卡、排版规范与基础组件库", string.IsNullOrWhiteSpace(summary) ? "在 Design System 画板绘制语义色卡、字号层级与核心可复用基础组件母版" : summary.Trim()),
        new("2", "阶段 2：绘制主页面与其余业务页面", "严格复用阶段 1 色卡与基础组件，使用 Auto Layout 绘制主页面及各子页面"),
        new("3", "阶段 3：布局审计与视觉一致性收尾", "执行布局检查，修正文本截断、重叠与对齐偏差")
    ];

    private static void EnsureDefaultOptions(List<PlanOptionDto> options)
    {
        if (options.Count == 0)
        {
            options.Add(new PlanOptionDto("editorial", "品牌展示高完成度方案", "层次丰富、强化品牌焦点与卡片留白", Recommended: true));
            options.Add(new PlanOptionDto("clean", "极简克制组件方案", "紧凑规整、适合后台或高密度工具界面", Recommended: false));
        }
        else if (!options.Any(o => o.Recommended))
        {
            options[0] = options[0] with { Recommended = true };
        }
    }
}
