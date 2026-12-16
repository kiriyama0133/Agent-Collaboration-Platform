using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Design.Application;

/// <summary>
/// OpenPencil Plan 模式工作流编排器：只读画布探查 → <see cref="RequestPort"/> 视觉方案确认（含自定义设计指令） → 全量画布绘制与自检。
/// </summary>
internal static class DesignPlanWorkflow
{
    public const int MaxPlannerRounds = 12;

    private static readonly JsonSerializerOptions LooseJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private const string PlannerSystemInstructions = """
        你当前处于 OpenPencil 设计助手的 Plan（规划）阶段，仅挂载了只读探查工具（如读取节点、语义色板与风格指南），严禁尝试增删改节点。
        你可以并行读取画布状态与设计风格指南，随后【仅输出一个合法的 JSON 对象】（不要输出多余文字），格式严格如下：
        {
          "title": "设计方案标题",
          "summary": "布局结构、配色与排版思路摘要（1~3句）",
          "steps": [
            { "id": "1", "title": "绘制步骤标题", "description": "容器尺寸、Auto Layout 与关键图层说明" }
          ],
          "question": "向用户确认视觉风格或版式取舍的问题",
          "options": [
            { "id": "opt_1", "label": "推荐视觉方案名称", "description": "配色与布局特点", "recommended": true },
            { "id": "opt_2", "label": "备选视觉方案名称", "description": "替代风格或紧凑版式", "recommended": false }
          ]
        }
        """;

    private const string ExecutorSystemInstructions =
        "你当前处于 OpenPencil 的 Execute（绘制）阶段，已解锁全部画布读写工具。请严格按照用户审批通过的设计步骤、所选方案与附加自定义指令完成绘制及布局审计。";

    public static async Task ExecuteAsync(
        Func<string, string?, IReadOnlyList<IClientTool>, int, ChatClientAgent> agentFactory,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IClientTool> allTools,
        DesignTurnState state,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var readOnlyTools = allTools.Where(t => IsReadOnlyDesignTool(t.Definition.Name)).ToList();
        PlanProposalDto? currentProposal = null;

        Func<string, IWorkflowContext, CancellationToken, ValueTask<PlanProposalDto>> planPhase = async (_, _, ct) =>
        {
            var plannerRounds = Math.Min(MaxPlannerRounds, state.MaxRounds);
            var plannerAgent = agentFactory("MafDesignPlannerAgent", PlannerSystemInstructions, readOnlyTools, plannerRounds);

            var rawPlanJson = new StringBuilder();
            await foreach (var update in plannerAgent.RunStreamingAsync(baseMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    rawPlanJson.Append(update.Text);
                }
            }

            currentProposal = ParsePlanProposal(rawPlanJson.ToString());
            state.AddStep(new ChatTraceStep(
                "thought",
                $"已生成设计规划：{currentProposal.Title}（共 {currentProposal.Steps.Count} 步）",
                null,
                null,
                null,
                0,
                false));
            return currentProposal;
        };

        Func<PlanDecisionDto, IWorkflowContext, CancellationToken, ValueTask<string>> executePhase = async (decision, _, ct) =>
        {
            if (!decision.Approved)
            {
                var cancelNote = string.IsNullOrWhiteSpace(decision.CustomInput)
                    ? "已根据你的选择取消本次设计计划，画布保持原状未做修改。"
                    : $"已取消本次设计计划（备注：{decision.CustomInput.Trim()}），画布保持原状未做修改。";
                state.Answer.Append(cancelNote);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(cancelNote), ct);
                return cancelNote;
            }

            var plan = currentProposal ?? ParsePlanProposal(string.Empty);
            var approvalContext = BuildApprovedExecutionPrompt(plan, decision);
            var execMessages = new List<ChatMessage>(baseMessages)
            {
                new(ChatRole.User, approvalContext)
            };

            state.ResetRoundCountersForNextPhase();
            var executorAgent = agentFactory("MafDesignExecutorAgent", ExecutorSystemInstructions, allTools, state.MaxRounds);

            await foreach (var update in executorAgent.RunStreamingAsync(execMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    state.Answer.Append(update.Text);
                    await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), ct);
                }
            }

            return state.Answer.ToString();
        };

        var plannerNode = planPhase.BindAsExecutor("DesignPlannerExecutor");
        var approvalPort = RequestPort.Create<PlanProposalDto, PlanDecisionDto>("DesignPlanApprovalPort");
        var executorNode = executePhase.BindAsExecutor("DesignPlanExecutor");

        var workflow = new WorkflowBuilder(plannerNode)
            .WithName("MafDesignPlanWorkflow")
            .AddEdge(plannerNode, approvalPort)
            .AddEdge(approvalPort, executorNode)
            .WithOutputFrom(executorNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start", cancellationToken: cancellationToken);
        await foreach (var wfEvent in run.WatchStreamAsync(cancellationToken))
        {
            if (wfEvent is RequestInfoEvent reqInfo
                && reqInfo.Request.TryGetDataAs<PlanProposalDto>(out var proposal)
                && proposal is not null)
            {
                await writer.WriteAsync(ChatStreamEvents.PlanApprovalRequested(proposal), cancellationToken);

                PlanDecisionDto decision;
                if (registerPlanWaiter is not null)
                {
                    var waiter = registerPlanWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    var rec = proposal.Options.FirstOrDefault(o => o.Recommended) ?? proposal.Options.FirstOrDefault();
                    decision = new PlanDecisionDto(true, rec?.Id, rec?.Label, null);
                }

                await writer.WriteAsync(ChatStreamEvents.PlanApprovalResolved(decision), cancellationToken);
                await run.SendResponseAsync(reqInfo.Request.CreateResponse(decision));
            }
        }
    }

    internal static bool IsReadOnlyDesignTool(string name)
    {
        var lower = name.ToLowerInvariant();
        return !(lower.Contains("create") || lower.Contains("update") || lower.Contains("upsert")
            || lower.Contains("delete") || lower.Contains("remove") || lower.Contains("reparent")
            || lower.Contains("duplicate") || lower.Contains("arrange") || lower.Contains("instantiate")
            || lower.Contains("switch_page") || lower.Contains("add_page") || lower.Contains("rename")
            || lower.Contains("draw") || lower.Contains("batch") || lower.Contains("write"));
    }

    internal static PlanProposalDto ParsePlanProposal(string rawText)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var cleaned = ExtractJsonObject(rawText);
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<RawPlanSchema>(cleaned, LooseJsonOptions);
                if (parsed is not null && (!string.IsNullOrWhiteSpace(parsed.Title) || parsed.Steps is { Count: > 0 }))
                {
                    var steps = (parsed.Steps ?? [])
                        .Where(s => !string.IsNullOrWhiteSpace(s.Title))
                        .Select((s, idx) => new PlanStepDto(
                            string.IsNullOrWhiteSpace(s.Id) ? (idx + 1).ToString() : s.Id!,
                            s.Title!.Trim(),
                            (s.Description ?? string.Empty).Trim()))
                        .ToList();

                    if (steps.Count == 0)
                    {
                        steps.Add(new PlanStepDto("1", "构建画布容器与核心图层层级", parsed.Summary ?? string.Empty));
                    }

                    var options = (parsed.Options ?? [])
                        .Where(o => !string.IsNullOrWhiteSpace(o.Label))
                        .Select((o, idx) => new PlanOptionDto(
                            string.IsNullOrWhiteSpace(o.Id) ? $"opt_{idx + 1}" : o.Id!,
                            o.Label!.Trim(),
                            (o.Description ?? string.Empty).Trim(),
                            o.Recommended ?? (idx == 0)))
                        .ToList();

                    EnsureDefaultOptions(options);

                    return new PlanProposalDto(
                        requestId,
                        string.IsNullOrWhiteSpace(parsed.Title) ? "画布设计方案规划" : parsed.Title.Trim(),
                        string.IsNullOrWhiteSpace(parsed.Summary) ? "已完成画布结构与风格规范只读探查，确认视觉方向后开始绘制。" : parsed.Summary.Trim(),
                        steps,
                        string.IsNullOrWhiteSpace(parsed.Question) ? "请选择视觉风格或结构方案（也可补充自定义设计要求）：" : parsed.Question.Trim(),
                        options);
                }
            }
            catch (JsonException)
            {
            }
        }

        var fallbackSummary = string.IsNullOrWhiteSpace(rawText)
            ? "已完成画布探索，请确认绘制方案或输入自定义补充要求。"
            : rawText.Trim();
        var fallbackSteps = new List<PlanStepDto>
        {
            new("1", "按选定设计风格构建画布层级并执行布局审计", string.Empty)
        };
        var defaultOpts = new List<PlanOptionDto>();
        EnsureDefaultOptions(defaultOpts);

        return new PlanProposalDto(
            requestId,
            "画布设计计划确认",
            fallbackSummary.Length <= 600 ? fallbackSummary : $"{fallbackSummary[..600]}…",
            fallbackSteps,
            "请选择视觉方案（也可补充自定义设计指令）：",
            defaultOpts);
    }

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

    private static string ExtractJsonObject(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var first = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        return first >= 0 && last > first ? text[first..(last + 1)] : string.Empty;
    }

    private static string BuildApprovedExecutionPrompt(PlanProposalDto plan, PlanDecisionDto decision)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Human-in-the-Loop 设计规划已批准，现在进入画布读写绘制阶段]");
        sb.AppendLine($"设计标题：{plan.Title}");
        sb.AppendLine($"设计思路：{plan.Summary}");
        sb.AppendLine("批准步骤：");
        foreach (var step in plan.Steps)
        {
            sb.AppendLine($"- [{step.Id}] {step.Title}{(string.IsNullOrWhiteSpace(step.Description) ? string.Empty : $"：{step.Description}")}");
        }

        if (!string.IsNullOrWhiteSpace(decision.SelectedOptionLabel))
        {
            sb.AppendLine($"用户选定的视觉方向：{decision.SelectedOptionLabel}");
        }

        if (!string.IsNullOrWhiteSpace(decision.CustomInput))
        {
            sb.AppendLine($"用户附加的自定义设计要求（最高优先级，必须严格遵守）：{decision.CustomInput.Trim()}");
        }

        sb.AppendLine("请严格按以上方案调用画布绘制与审计预览工具完成设计，并输出简洁的完成总结。");
        return sb.ToString();
    }

    private sealed record RawPlanSchema(
        string? Title,
        string? Summary,
        List<RawPlanStep>? Steps,
        string? Question,
        List<RawPlanOption>? Options);

    private sealed record RawPlanStep(string? Id, string? Title, string? Description);
    private sealed record RawPlanOption(string? Id, string? Label, string? Description, bool? Recommended);
}
