using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Study 模式（Scaffolded Socratic Learning）MAF 工作流编排器：
/// - 开课首轮：只读源码探查建图（CurriculumBuilder）→ RequestPort 路线确认（支持跳过单元/选起点/自定义偏好）→ 首单元 Visual-first 讲解与苏格拉底提问；
/// - 后续回合：短回合自适应循环（路由快捷动作或评估作答理解度 → 掌握则推进下一单元 / 有盲区则降脚手架定向补讲 / 全部掌握则总结迁移），每轮持久化 StudyState 到 SQLite。
/// </summary>
internal static class AgentStudyWorkflow
{
    public const int MaxCurriculumRounds = 6;

    private const string CurriculumBuilderInstructions = """
        你当前处于 Study 模式的「课程大纲与知识图谱构建」阶段（只读探索，严禁尝试修改项目源码）。
        请用尽量少的只读工具调用（建议 2~4 次，定位关键入口与核心文件即可，切勿遍历整个仓库）了解工作区代码，随后立即按「自顶向下 + 依赖先后」拆解为 3~6 个递进学习单元，并【仅输出一个合法 JSON 对象】（不要输出多余闲聊或工具调用标签），格式严格如下：
        {
          "learningObjective": "一句话清晰描述本次学习目标",
          "summary": "整体知识脉络与学习路线说明（1~3句）",
          "units": [
            {
              "id": "u1",
              "concept": "核心概念/模块名称",
              "objective": "学完本单元应能独立解释或掌握什么",
              "prerequisites": [],
              "presentationType": "mermaid_flow"
            }
          ],
          "graph": {
            "nodes": [
              { "id": "u1", "label": "简短节点名", "summary": "一句话职责说明", "unitId": "u1" }
            ],
            "edges": [
              { "from": "u1", "to": "u2", "label": "依赖/调用关系" }
            ]
          },
          "question": "请确认这份学习路线：你可以取消勾选已掌握的单元、指定起始单元，或补充你的学习侧重点。"
        }
        presentationType 可选值：mermaid_sequence | mermaid_flow | code_walkthrough | graph_focus。
        """;

    private const string EvaluatorInstructions = """
        你当前处于 Study 模式的「理解度评估器（Understanding Evaluator）」。
        根据当前教学单元目标、上一轮提问与学习者的最新输入，判断学习者的意图与掌握程度，并【仅输出一个合法 JSON 对象】：
        {
          "intent": "answer",
          "mastery": "mastered",
          "strengths": "回答正确的关键点",
          "gaps": "遗漏或存在误区的点（若完全正确可留空）",
          "nextAction": "advance",
          "briefFeedback": "1~2句简明鼓励或纠偏提示"
        }
        字段约束：
        - intent: "answer"（尝试回答问题） | "question"（学习者主动追问某个细节） | "new_topic"（学习者明确要求换一个全新课题重新建纲）
        - mastery: "mastered"（核心原理理解充分，可推进下一单元） | "partial"（答对部分但有遗漏） | "misconception"（存在明显概念混淆）
        - nextAction: "advance" | "give_hint" | "clarify"
        """;

    public static async Task ExecuteAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? registerStudyWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions = null)
    {
        var studyTools = allTools.Where(t => IsStudyAllowedToolName(t.Definition.Name)).ToList();
        var latestUserPrompt = baseMessages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var existingState = await StudyStateRepository.LoadAsync(store, conversationId, cancellationToken);

        if (existingState is null || string.Equals(existingState.Phase, "planning", StringComparison.OrdinalIgnoreCase))
        {
            await RunCurriculumWorkflowAsync(
                agentFactory, store, conversationId, baseMessages, studyTools, state,
                registerStudyWaiter, writer, cancellationToken, mcpServerInstructions);
            return;
        }

        if (string.Equals(existingState.Phase, "completed", StringComparison.OrdinalIgnoreCase))
        {
            var shortcut = StudyStateRepository.TryParseShortcut(latestUserPrompt);
            if (shortcut is { Kind: "jump", TargetUnitId: { } targetId })
            {
                var jumped = StudyStateRepository.JumpToUnit(existingState, targetId);
                await PresentUnitAndPersistAsync(
                    agentFactory, store, conversationId, baseMessages, studyTools, state, jumped,
                    evaluationFeedback: null, writer, cancellationToken, mcpServerInstructions);
                return;
            }

            // 已完成复盘后再次提出新主题，自动开启新一轮路线建图
            await RunCurriculumWorkflowAsync(
                agentFactory, store, conversationId, baseMessages, studyTools, state,
                registerStudyWaiter, writer, cancellationToken, mcpServerInstructions);
            return;
        }

        await RunLearningTurnAsync(
            agentFactory, store, conversationId, baseMessages, latestUserPrompt, studyTools,
            state, existingState, registerStudyWaiter, writer, cancellationToken, mcpServerInstructions);
    }

    /// <summary>物理隔离：禁止工作区文件与终端写入工具，允许只读源码探查及外部画布插件工具（如 OpenPencil 知识图谱）。</summary>
    internal static bool IsStudyAllowedToolName(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower is "write_file" or "edit_file" or "delete_entry" or "create_dir" or "rename_entry" or "move_entry"
            or "run_command" or "run_ssh")
        {
            return false;
        }

        // 兜底屏蔽通用写文件/终端工具名，但放行非工作区只读或画布图谱类插件工具
        if (lower.Contains("shell") || lower.Contains("exec_command") || lower.Contains("delete_file") || lower.Contains("write_"))
        {
            return false;
        }

        return true;
    }

    private static async Task RunCurriculumWorkflowAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> studyTools,
        AgentTurnState state,
        Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? registerStudyWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        StudyPlanProposalDto? currentProposal = null;

        Func<string, IWorkflowContext, CancellationToken, ValueTask<StudyPlanProposalDto>> buildPhase = async (_, _, ct) =>
        {
            var rounds = Math.Min(MaxCurriculumRounds, state.MaxRounds);
            var builder = agentFactory("MafStudyCurriculumAgent", CurriculumBuilderInstructions, studyTools, rounds);

            var rawJson = new StringBuilder();
            await foreach (var update in builder.RunStreamingAsync(baseMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text)) rawJson.Append(update.Text);
            }

            var parsedProposal = TryParseStudyPlanProposal(rawJson.ToString());
            if (parsedProposal is null)
            {
                // 若探索阶段耗尽工具轮次或泄漏 DSML 未输出合法 JSON，追加一轮无工具收敛调用强制输出结构化路线
                var synthMessages = new List<ChatMessage>(baseMessages);
                var cleanedDraft = AgentMessageFactory.StripLeakedToolMarkup(rawJson.ToString());
                if (!string.IsNullOrEmpty(cleanedDraft))
                {
                    synthMessages.Add(new ChatMessage(ChatRole.Assistant, cleanedDraft));
                }

                synthMessages.Add(new ChatMessage(
                    ChatRole.User,
                    "请停止调用任何工具，直接根据刚才查阅到的工作区信息，仅输出上述规定格式的合法 JSON 学习路线对象。"));

                var synthesizer = agentFactory("MafStudyCurriculumSynthesizer", CurriculumBuilderInstructions, Array.Empty<IAgentTool>(), 1);
                var synthJson = new StringBuilder();
                await foreach (var update in synthesizer.RunStreamingAsync(synthMessages, cancellationToken: ct))
                {
                    if (!string.IsNullOrEmpty(update.Text)) synthJson.Append(update.Text);
                }

                parsedProposal = ParseStudyPlanProposal(synthJson.ToString());
            }

            currentProposal = parsedProposal;
            state.AddStep(new ChatTraceStep(
                "thought",
                $"已构建学习路线：{currentProposal.LearningObjective}（共 {currentProposal.Units.Count} 个单元）",
                null, null, null, 0, false));
            return currentProposal;
        };

        Func<StudyPlanDecisionDto, IWorkflowContext, CancellationToken, ValueTask<string>> startLearningPhase = async (decision, _, ct) =>
        {
            if (!decision.Approved)
            {
                var cancelNote = string.IsNullOrWhiteSpace(decision.CustomInput)
                    ? "已取消本次学习路线，你可以随时换一个主题重新开始。"
                    : $"已取消本次学习路线（备注：{decision.CustomInput.Trim()}）。";
                state.AppendAnswer(cancelNote);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(cancelNote), ct);
                return cancelNote;
            }

            var proposal = currentProposal ?? ParseStudyPlanProposal(string.Empty);
            var initialState = StudyStateRepository.InitializeFromDecision(proposal, decision);
            state.ResetForNextPhase();

            if (initialState.Phase == "completed")
            {
                await PresentSynthesisAndPersistAsync(
                    agentFactory, store, conversationId, baseMessages, studyTools, state, initialState,
                    writer, ct, mcpServerInstructions);
            }
            else
            {
                await PresentUnitAndPersistAsync(
                    agentFactory, store, conversationId, baseMessages, studyTools, state, initialState,
                    evaluationFeedback: null, writer, ct, mcpServerInstructions);
            }

            return state.GetAnswer();
        };

        var builderNode = buildPhase.BindAsExecutor("StudyCurriculumBuilder");
        var confirmPort = RequestPort.Create<StudyPlanProposalDto, StudyPlanDecisionDto>("StudyCurriculumPort");
        var firstUnitNode = startLearningPhase.BindAsExecutor("StudyFirstUnitPresenter");

        var workflow = new WorkflowBuilder(builderNode)
            .WithName("MafAgentStudyCurriculumWorkflow")
            .AddEdge(builderNode, confirmPort)
            .AddEdge(confirmPort, firstUnitNode)
            .WithOutputFrom(firstUnitNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start", cancellationToken: cancellationToken);
        await foreach (var wfEvent in run.WatchStreamAsync(cancellationToken))
        {
            if (wfEvent is RequestInfoEvent reqInfo
                && reqInfo.Request.TryGetDataAs<StudyPlanProposalDto>(out var proposal)
                && proposal is not null)
            {
                await writer.WriteAsync(ChatStreamEvents.StudyPlanRequested(proposal), cancellationToken);

                StudyPlanDecisionDto decision;
                if (registerStudyWaiter is not null)
                {
                    var waiter = registerStudyWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    decision = new StudyPlanDecisionDto(Approved: true);
                }

                await writer.WriteAsync(ChatStreamEvents.StudyPlanResolved(decision), cancellationToken);
                await run.SendResponseAsync(reqInfo.Request.CreateResponse(decision));
            }
        }
    }

    private static async Task RunLearningTurnAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        string latestUserPrompt,
        IReadOnlyList<IAgentTool> studyTools,
        AgentTurnState state,
        StudyStateDto currentState,
        Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? registerStudyWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        var shortcut = StudyStateRepository.TryParseShortcut(latestUserPrompt);
        if (shortcut is { } sc)
        {
            switch (sc.Kind)
            {
                case "hint":
                    await PresentUnitAndPersistAsync(
                        agentFactory, store, conversationId, baseMessages, studyTools, state,
                        currentState with { CurrentAction = "give_hint" },
                        evaluationFeedback: "学习者主动请求提示，请降低脚手架难度给出关键线索，不要直接剧透最终答案。",
                        writer, cancellationToken, mcpServerInstructions);
                    return;
                case "source":
                    await PresentUnitAndPersistAsync(
                        agentFactory, store, conversationId, baseMessages, studyTools, state,
                        currentState with { CurrentAction = "code_walkthrough" },
                        evaluationFeedback: "学习者希望结合项目真实源码深入理解当前单元，请先用只读工具核对关键代码再对照讲解，并在结尾保留一个检验提问。",
                        writer, cancellationToken, mcpServerInstructions);
                    return;
                case "advance":
                {
                    var advanced = StudyStateRepository.AdvanceUnit(currentState, "mastered");
                    if (advanced.Phase == "completed")
                    {
                        await PresentSynthesisAndPersistAsync(
                            agentFactory, store, conversationId, baseMessages, studyTools, state, advanced,
                            writer, cancellationToken, mcpServerInstructions);
                    }
                    else
                    {
                        await PresentUnitAndPersistAsync(
                            agentFactory, store, conversationId, baseMessages, studyTools, state, advanced,
                            evaluationFeedback: "学习者已掌握上一单元，请自然承接并开始讲解本单元。",
                            writer, cancellationToken, mcpServerInstructions);
                    }
                    return;
                }
                case "jump" when !string.IsNullOrWhiteSpace(sc.TargetUnitId):
                {
                    var jumped = StudyStateRepository.JumpToUnit(currentState, sc.TargetUnitId);
                    await PresentUnitAndPersistAsync(
                        agentFactory, store, conversationId, baseMessages, studyTools, state, jumped,
                        evaluationFeedback: "学习者主动点击知识图谱跳转到本单元，请直接讲解本单元核心内容与主动回忆提问。",
                        writer, cancellationToken, mcpServerInstructions);
                    return;
                }
                case "finish":
                {
                    var completed = currentState with { Phase = "completed", CurrentAction = "review" };
                    await PresentSynthesisAndPersistAsync(
                        agentFactory, store, conversationId, baseMessages, studyTools, state, completed,
                        writer, cancellationToken, mcpServerInstructions);
                    return;
                }
            }
        }

        // 自然语言输入：使用 MAF 短回合图 Evaluator → (Advance / Clarify / NewTopic)
        var currentUnit = currentState.Units.ElementAtOrDefault(currentState.CurrentUnitIndex);
        var eval = await EvaluateUnderstandingAsync(agentFactory, currentState, currentUnit, latestUserPrompt, state, cancellationToken);

        if (string.Equals(eval.Intent, "new_topic", StringComparison.OrdinalIgnoreCase))
        {
            await RunCurriculumWorkflowAsync(
                agentFactory, store, conversationId, baseMessages, studyTools, state,
                registerStudyWaiter, writer, cancellationToken, mcpServerInstructions);
            return;
        }

        if (string.Equals(eval.Intent, "question", StringComparison.OrdinalIgnoreCase))
        {
            var nextState = currentState with { CurrentAction = "clarify" };
            await PresentUnitAndPersistAsync(
                agentFactory, store, conversationId, baseMessages, studyTools, state, nextState,
                evaluationFeedback: $"学习者在当前单元提出了追问：{latestUserPrompt}。请先清晰回答追问，再把思路平滑拉回当前单元的检验问题。",
                writer, cancellationToken, mcpServerInstructions);
            return;
        }

        if (string.Equals(eval.Mastery, "mastered", StringComparison.OrdinalIgnoreCase))
        {
            var advanced = StudyStateRepository.AdvanceUnit(currentState, "mastered");
            var feedback = $"[理解度评估：已掌握] 正确点：{eval.Strengths}。简要反馈：{eval.BriefFeedback}。请先肯定学习者的回答，再自然过渡到下一单元。";
            if (advanced.Phase == "completed")
            {
                await PresentSynthesisAndPersistAsync(
                    agentFactory, store, conversationId, baseMessages, studyTools, state, advanced,
                    writer, cancellationToken, mcpServerInstructions, feedback);
            }
            else
            {
                await PresentUnitAndPersistAsync(
                    agentFactory, store, conversationId, baseMessages, studyTools, state, advanced,
                    evaluationFeedback: feedback, writer, cancellationToken, mcpServerInstructions);
            }
            return;
        }

        var updated = StudyStateRepository.RecordWeakPoints(
            currentState,
            eval.Gaps,
            string.IsNullOrWhiteSpace(eval.NextAction) ? "give_hint" : eval.NextAction);
        var remediationFeedback =
            $"[理解度评估：{eval.Mastery}] 正确点：{eval.Strengths}；盲区/误区：{eval.Gaps}；建议动作：{updated.CurrentAction}。" +
            "请先肯定答对的部分，再精准指出遗漏或误区，给出脚手架线索或换一个更具体的角度再次提问，暂不推进到下一单元。";

        await PresentUnitAndPersistAsync(
            agentFactory, store, conversationId, baseMessages, studyTools, state, updated,
            evaluationFeedback: remediationFeedback, writer, cancellationToken, mcpServerInstructions);
    }

    private static async Task<StudyEvaluationResult> EvaluateUnderstandingAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        StudyStateDto studyState,
        StudyUnitDto? currentUnit,
        string learnerInput,
        AgentTurnState state,
        CancellationToken cancellationToken)
    {
        var evaluator = agentFactory("MafStudyEvaluatorAgent", EvaluatorInstructions, [], 1);
        var evalPrompt = new StringBuilder();
        evalPrompt.AppendLine($"学习总目标：{studyState.LearningObjective}");
        if (currentUnit is not null)
        {
            evalPrompt.AppendLine($"当前单元：[{currentUnit.Id}] {currentUnit.Concept}");
            evalPrompt.AppendLine($"单元目标：{currentUnit.Objective}");
        }
        if (!string.IsNullOrWhiteSpace(studyState.LastQuestion))
        {
            evalPrompt.AppendLine($"上一轮提问：{studyState.LastQuestion}");
        }
        evalPrompt.AppendLine($"学习者最新输入：{learnerInput}");

        var raw = new StringBuilder();
        await foreach (var update in evaluator.RunStreamingAsync([new ChatMessage(ChatRole.User, evalPrompt.ToString())], cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text)) raw.Append(update.Text);
        }

        var parsed = ParseEvaluation(raw.ToString());
        state.AddStep(new ChatTraceStep(
            "thought",
            $"理解度评估：{parsed.Intent} / {parsed.Mastery} → {parsed.NextAction}",
            null, null, null, 0, false));
        return parsed;
    }

    private static async Task PresentUnitAndPersistAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> studyTools,
        AgentTurnState state,
        StudyStateDto studyState,
        string? evaluationFeedback,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        await StudyStateRepository.SaveAsync(store, conversationId, studyState, cancellationToken);
        await writer.WriteAsync(ChatStreamEvents.StudyStateUpdated(studyState), cancellationToken);

        var currentUnit = studyState.Units.ElementAtOrDefault(studyState.CurrentUnitIndex);
        var instructions = BuildUnitPresenterInstructions(studyState, currentUnit, evaluationFeedback, mcpServerInstructions);
        var presenter = agentFactory("MafStudyPresenterAgent", instructions, studyTools, state.MaxRounds);

        var output = new StringBuilder();
        await foreach (var update in presenter.RunStreamingAsync(baseMessages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                output.Append(update.Text);
                state.AppendAnswer(update.Text);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
            }
        }

        var extractedQuestion = ExtractLastQuestion(output.ToString());
        if (!string.IsNullOrWhiteSpace(extractedQuestion))
        {
            var withQuestion = studyState with { LastQuestion = extractedQuestion };
            await StudyStateRepository.SaveAsync(store, conversationId, withQuestion, cancellationToken);
            await writer.WriteAsync(ChatStreamEvents.StudyStateUpdated(withQuestion), cancellationToken);
        }
    }

    private static async Task PresentSynthesisAndPersistAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> studyTools,
        AgentTurnState state,
        StudyStateDto completedState,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions,
        string? extraFeedback = null)
    {
        await StudyStateRepository.SaveAsync(store, conversationId, completedState, cancellationToken);
        await writer.WriteAsync(ChatStreamEvents.StudyStateUpdated(completedState), cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("你当前处于 Study 模式的「总结与迁移」阶段，所有核心单元已完成。");
        sb.AppendLine($"学习总目标：{completedState.LearningObjective}");
        sb.AppendLine("各单元掌握情况：");
        foreach (var u in completedState.Units)
        {
            sb.Append($"- [{u.Id}] {u.Concept}（状态：{u.Mastery}）");
            if (!string.IsNullOrWhiteSpace(u.WeakPoints)) sb.Append($" | 曾遇到的盲区：{u.WeakPoints}");
            sb.AppendLine();
        }
        if (!string.IsNullOrWhiteSpace(extraFeedback)) sb.AppendLine(extraFeedback);
        sb.AppendLine("请输出：1）一张全局串联的 Mermaid 知识总览图；2）精炼的核心心智模型总结（重点回顾曾卡壳的盲区）；3）1~2 道贴近真实工程的跨模块迁移思考题。");
        if (!string.IsNullOrWhiteSpace(mcpServerInstructions)) sb.AppendLine().AppendLine(mcpServerInstructions);

        var synthesizer = agentFactory("MafStudySynthesisAgent", sb.ToString(), studyTools, state.MaxRounds);
        await foreach (var update in synthesizer.RunStreamingAsync(baseMessages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                state.AppendAnswer(update.Text);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
            }
        }
    }

    private static string BuildUnitPresenterInstructions(
        StudyStateDto studyState,
        StudyUnitDto? unit,
        string? evaluationFeedback,
        string? mcpServerInstructions)
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是一名采用「脚手架式苏格拉底教学（Scaffolded Socratic Learning）」的资深技术导师。");
        sb.AppendLine($"总学习目标：{studyState.LearningObjective}");
        if (!string.IsNullOrWhiteSpace(studyState.UserPreference))
        {
            sb.AppendLine($"学习者自定义偏好（必须遵守）：{studyState.UserPreference}");
        }

        if (unit is not null)
        {
            sb.AppendLine($"当前单元（第 {studyState.CurrentUnitIndex + 1}/{studyState.Units.Count} 节）：[{unit.Id}] {unit.Concept}");
            sb.AppendLine($"本单元目标：{unit.Objective}");
            sb.AppendLine($"推荐视觉呈现方式：{unit.PresentationType}；当前教学动作：{studyState.CurrentAction}");
        }

        if (!string.IsNullOrWhiteSpace(evaluationFeedback))
        {
            sb.AppendLine(evaluationFeedback);
        }

        sb.AppendLine("""
            教学输出硬性要求：
            1. 严格只讲当前单元，严禁一次性把后续单元的内容全部剧透。
            2. Visual-first：优先用标准 Mermaid 图（`flowchart` / `sequenceDiagram` / `classDiagram`）直观呈现调用链、数据流或依赖关系，再配简明文字与真实源码导读（可按需调用只读工具核对源码）。
            3. 主动回忆（Active Recall）：在回复最后用「**思考题**」单独抛出 **1 个**有针对性的苏格拉底问题，引导学习者自己推导结论，不要直接把该题答案写出来。
            """);

        if (!string.IsNullOrWhiteSpace(mcpServerInstructions))
        {
            sb.AppendLine().AppendLine(mcpServerInstructions);
        }

        return sb.ToString();
    }

    internal static StudyPlanProposalDto ParseStudyPlanProposal(string rawText)
    {
        var parsed = TryParseStudyPlanProposal(rawText);
        if (parsed is not null) return parsed;

        var requestId = Guid.NewGuid().ToString("N");
        var sanitized = AgentMessageFactory.StripLeakedToolMarkup(rawText);
        var fallbackUnits = new List<StudyUnitDto>
        {
            new("u1", "全局定位与核心职责", "理解该主题在系统中的位置与解决的问题", [], "mermaid_flow", "not_started"),
            new("u2", "核心流程与源码机制", "串联关键数据结构与运行期调用链", ["u1"], "mermaid_sequence", "not_started"),
            new("u3", "边界条件与工程迁移", "掌握并发/异常边界并应用到新场景", ["u2"], "code_walkthrough", "not_started")
        };
        return new StudyPlanProposalDto(
            RequestId: requestId,
            LearningObjective: "结构化渐进学习路线",
            Summary: string.IsNullOrWhiteSpace(sanitized) ? "已生成三阶段脚手架学习路线。" : sanitized[..Math.Min(300, sanitized.Length)],
            Units: fallbackUnits,
            Graph: NormalizeGraph(null, fallbackUnits),
            Question: "请确认学习路线：可取消勾选已掌握的单元、点选起点，或补充自定义侧重点。");
    }

    internal static StudyPlanProposalDto? TryParseStudyPlanProposal(string rawText)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var sanitized = AgentMessageFactory.StripLeakedToolMarkup(rawText);
        var cleaned = ExtractJsonObject(sanitized);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        try
        {
            var parsed = JsonSerializer.Deserialize<RawStudyPlanSchema>(cleaned, StudyStateRepository.JsonOptions);
            if (parsed is not null && parsed.Units is { Count: > 0 })
            {
                var units = parsed.Units
                    .Where(u => !string.IsNullOrWhiteSpace(u.Concept))
                    .Select((u, idx) => new StudyUnitDto(
                        Id: string.IsNullOrWhiteSpace(u.Id) ? $"u{idx + 1}" : u.Id!.Trim(),
                        Concept: u.Concept!.Trim(),
                        Objective: (u.Objective ?? string.Empty).Trim(),
                        Prerequisites: (u.Prerequisites ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList(),
                        PresentationType: string.IsNullOrWhiteSpace(u.PresentationType) ? "mermaid_flow" : u.PresentationType!.Trim(),
                        Mastery: "not_started"))
                    .ToList();

                if (units.Count > 0)
                {
                    var graph = NormalizeGraph(parsed.Graph, units);
                    return new StudyPlanProposalDto(
                        RequestId: requestId,
                        LearningObjective: string.IsNullOrWhiteSpace(parsed.LearningObjective) ? "主题深度学习路线" : parsed.LearningObjective.Trim(),
                        Summary: string.IsNullOrWhiteSpace(parsed.Summary) ? "已按依赖关系拆解为渐进式学习单元。" : parsed.Summary.Trim(),
                        Units: units,
                        Graph: graph,
                        Question: string.IsNullOrWhiteSpace(parsed.Question)
                            ? "请确认学习路线：可取消勾选已掌握的单元、点选起点，或补充自定义侧重点。"
                            : parsed.Question.Trim());
                }
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static StudyKnowledgeGraphDto NormalizeGraph(RawStudyGraph? raw, List<StudyUnitDto> units)
    {
        var nodes = (raw?.Nodes ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n.Id) && !string.IsNullOrWhiteSpace(n.Label))
            .Select(n => new StudyGraphNodeDto(
                n.Id!.Trim(),
                n.Label!.Trim(),
                (n.Summary ?? string.Empty).Trim(),
                string.IsNullOrWhiteSpace(n.UnitId) ? n.Id!.Trim() : n.UnitId!.Trim()))
            .ToList();

        if (nodes.Count == 0)
        {
            nodes = units.Select(u => new StudyGraphNodeDto(u.Id, u.Concept, u.Objective, u.Id)).ToList();
        }

        var nodeIdSet = nodes.Select(n => n.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var edges = (raw?.Edges ?? [])
            .Where(e => !string.IsNullOrWhiteSpace(e.From) && !string.IsNullOrWhiteSpace(e.To)
                && nodeIdSet.Contains(e.From!.Trim()) && nodeIdSet.Contains(e.To!.Trim()))
            .Select(e => new StudyGraphEdgeDto(e.From!.Trim(), e.To!.Trim(), string.IsNullOrWhiteSpace(e.Label) ? null : e.Label!.Trim()))
            .ToList();

        if (edges.Count == 0 && nodes.Count > 1)
        {
            for (var i = 0; i < nodes.Count - 1; i++)
            {
                edges.Add(new StudyGraphEdgeDto(nodes[i].Id, nodes[i + 1].Id, "进阶"));
            }
        }

        return new StudyKnowledgeGraphDto(nodes, edges);
    }

    private static StudyEvaluationResult ParseEvaluation(string rawText)
    {
        var cleaned = ExtractJsonObject(rawText);
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<StudyEvaluationResult>(cleaned, StudyStateRepository.JsonOptions);
                if (parsed is not null && !string.IsNullOrWhiteSpace(parsed.Intent))
                {
                    return parsed;
                }
            }
            catch (JsonException)
            {
            }
        }

        return new StudyEvaluationResult("answer", "partial", string.Empty, string.Empty, "clarify", string.Empty);
    }

    private static string? ExtractLastQuestion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].Contains('？') || lines[i].Contains('?'))
            {
                return lines[i].Length <= 300 ? lines[i] : lines[i][..300];
            }
        }
        return null;
    }

    private static string ExtractJsonObject(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var first = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        return first >= 0 && last > first ? text[first..(last + 1)] : string.Empty;
    }

    private sealed record RawStudyPlanSchema(
        string? LearningObjective,
        string? Summary,
        List<RawStudyUnit>? Units,
        RawStudyGraph? Graph,
        string? Question);

    private sealed record RawStudyUnit(
        string? Id,
        string? Concept,
        string? Objective,
        List<string>? Prerequisites,
        string? PresentationType);

    private sealed record RawStudyGraph(
        List<RawStudyNode>? Nodes,
        List<RawStudyEdge>? Edges);

    private sealed record RawStudyNode(string? Id, string? Label, string? Summary, string? UnitId);
    private sealed record RawStudyEdge(string? From, string? To, string? Label);

    private sealed record StudyEvaluationResult(
        string Intent,
        string Mastery,
        string Strengths,
        string Gaps,
        string NextAction,
        string BriefFeedback);
}
