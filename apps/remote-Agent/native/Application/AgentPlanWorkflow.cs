using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Plan 模式工作流编排器：只读工具物理隔离探索 → <see cref="RequestPort"/> 人工确认（含自定义附加指令） → 全量工具读写执行。
/// </summary>
internal static class AgentPlanWorkflow
{
    public const int MaxPlannerRounds = 15;

    private static readonly JsonSerializerOptions LooseJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private const string PlannerSystemInstructions = """
        你当前处于 Microsoft Agent Framework 的 Plan（规划）阶段，仅挂载了只读探索工具，严禁尝试修改任何文件。
        你可以并行调用多个只读工具快速了解项目结构与源码，随后【仅输出一个合法的 JSON 对象】（不要输出多余闲聊），格式严格如下：
        {
          "title": "简明计划标题",
          "summary": "整体架构与实现思路摘要（1~3句）",
          "steps": [
            { "id": "1", "title": "步骤标题", "description": "涉及文件与具体改动点" }
          ],
          "question": "向用户确认方案取舍或实现偏好的问题",
          "options": [
            { "id": "opt_1", "label": "推荐方案标题", "description": "方案细节说明", "recommended": true },
            { "id": "opt_2", "label": "备选方案标题", "description": "替代方案或最小改动策略", "recommended": false }
          ]
        }
        """;

    private const string ExecutorSystemInstructions =
        "你当前处于 Microsoft Agent Framework 的 Execute（执行）阶段，已获得完整读写与命令执行工具。请严格按照用户刚刚审批确认的计划步骤与附加自定义指令执行修改，完成后给出简明结果总结。";

    public static async Task ExecuteAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions = null)
    {
        var readOnlyTools = allTools.Where(t => IsReadOnlyToolName(t.Definition.Name)).ToList();
        PlanProposalDto? currentProposal = null;

        // executor的委托签名的回调定义
        Func<string, IWorkflowContext, CancellationToken, ValueTask<PlanProposalDto>> planPhase = async (_, _, ct) =>
        {
            var plannerRounds = Math.Min(MaxPlannerRounds, state.MaxRounds);
            var plannerAgent = agentFactory("MafPlannerAgent", PlannerSystemInstructions, readOnlyTools, plannerRounds);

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
                $"已生成执行计划：{currentProposal.Title}（共 {currentProposal.Steps.Count} 步）",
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
                    ? "已根据你的决定取消本次计划执行，未对工作区进行任何修改。"
                    : $"已取消本次计划执行（备注：{decision.CustomInput.Trim()}），未对工作区进行任何修改。";
                state.AppendAnswer(cancelNote);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(cancelNote), ct);
                return cancelNote;
            }

            var plan = currentProposal ?? ParsePlanProposal(string.Empty);
            var approvalContext = BuildApprovedExecutionPrompt(plan, decision);
            var execMessages = new List<ChatMessage>(baseMessages)
            {
                new(ChatRole.User, approvalContext)
            };

            state.ResetForNextPhase();
            var executorInstructions = string.IsNullOrWhiteSpace(mcpServerInstructions)
                ? ExecutorSystemInstructions
                : $"{ExecutorSystemInstructions}\n\n{mcpServerInstructions}";
            var executorAgent = agentFactory("MafExecutorAgent", executorInstructions, allTools, state.MaxRounds);

            await foreach (var update in executorAgent.RunStreamingAsync(execMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    state.AppendAnswer(update.Text);
                    await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), ct);
                }
            }

            return state.GetAnswer();
        };

        var plannerNode = planPhase.BindAsExecutor("PlannerExecutor");
        var approvalPort = RequestPort.Create<PlanProposalDto, PlanDecisionDto>("PlanApprovalPort");
        var executorNode = executePhase.BindAsExecutor("PlanExecutor");

        var workflow = new WorkflowBuilder(plannerNode)
            .WithName("MafAgentPlanWorkflow")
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

    internal static bool IsReadOnlyToolName(string name)
    {
        var lower = name.ToLowerInvariant();
        return !(lower.Contains("write") || lower.Contains("edit") || lower.Contains("create")
            || lower.Contains("delete") || lower.Contains("remove") || lower.Contains("rename")
            || lower.Contains("move") || lower.Contains("update") || lower.Contains("patch")
            || lower.Contains("command") || lower.Contains("shell") || lower.Contains("exec")
            || lower.Contains("add_page") || lower.Contains("batch"));
    }

    // 模型原始文本->结构化PlanProposalDTO解析器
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
                        steps.Add(new PlanStepDto("1", "按规划完成代码与配置修改", parsed.Summary ?? "执行目标变更并验证结果"));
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
                        string.IsNullOrWhiteSpace(parsed.Title) ? "执行计划提案" : parsed.Title.Trim(),
                        string.IsNullOrWhiteSpace(parsed.Summary) ? "已完成工作区只读探索，确认方案后开始执行。" : parsed.Summary.Trim(),
                        steps,
                        string.IsNullOrWhiteSpace(parsed.Question) ? "请选择执行方案（或填写自定义补充要求）：" : parsed.Question.Trim(),
                        options);
                }
            }
            catch (JsonException)
            {
            }
        }

        var sanitized = AgentMessageFactory.StripLeakedToolMarkup(rawText);
        var fallbackSummary = string.IsNullOrWhiteSpace(sanitized)
            ? "已完成工作区探索，请确认执行策略或输入补充说明。"
            : sanitized;
        var fallbackSteps = sanitized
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
        sb.AppendLine("[Human-in-the-Loop 计划已批准，现在进入读写执行阶段]");
        sb.AppendLine($"计划标题：{plan.Title}");
        sb.AppendLine($"计划摘要：{plan.Summary}");
        sb.AppendLine("批准步骤：");
        foreach (var step in plan.Steps)
        {
            sb.AppendLine($"- [{step.Id}] {step.Title}{(string.IsNullOrWhiteSpace(step.Description) ? string.Empty : $"：{step.Description}")}");
        }

        if (!string.IsNullOrWhiteSpace(decision.SelectedOptionLabel))
        {
            sb.AppendLine($"用户选择的执行方案：{decision.SelectedOptionLabel}");
        }

        if (!string.IsNullOrWhiteSpace(decision.CustomInput))
        {
            sb.AppendLine($"用户附加的自定义要求（最高优先级，必须严格遵守）：{decision.CustomInput.Trim()}");
        }

        sb.AppendLine("请严格遵照以上批准的方案与补充要求调用工具完成实施，并在完成后输出清晰简洁的改动总结。");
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
