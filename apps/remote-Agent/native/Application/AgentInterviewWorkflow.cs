using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Interview 模式（RAG 驱动的模拟技术面试）MAF 工作流编排器：
/// - 开场阶段：摸底知识库题库 → RequestPort 确认抽题数量/题型配比/侧重点 → 生成题单并出第 1 题（编码题自动创建 interview/qXX-*.ts）；
/// - 答题阶段：支持文字回答、点击「提交代码评审」（读取 .ts + 可选运行自测）、定向提示、跳过与提前交卷；
/// - 收尾阶段：汇总逐题得分、薄弱点与 RAG 复习出处，输出完整模拟面试报告。
/// </summary>
internal static class AgentInterviewWorkflow
{
    public const int MaxSetupRounds = 4;
    public const int MaxQuestionGenRounds = 6;
    public const int MaxPresentRounds = 6;
    public const int MaxReviewRounds = 6;

    private static readonly Regex FilePathRegex = new(@"interview/[A-Za-z0-9_\-./]+\.ts", RegexOptions.Compiled);

    private const string SetupPlannerInstructions = """
        你当前处于 Interview 模式的「题库摸底与面试配置规划」阶段。
        如果工具列表中存在 `rag_list_documents` 或 `rag_search`，请先调用 1~2 次了解用户本地知识库中已收录的面试题主题（不要过多调用）。
        随后【仅输出一个合法 JSON 对象】（不要输出多余文本或工具调用标签）：
        {
          "title": "本次模拟面试主题标题（如：前端核心原理与手写编码模拟面试）",
          "summary": "1~2句说明已从知识库检索到的题库范围及建议考察方式",
          "recommendedCount": 5,
          "recommendedMixMode": "mixed",
          "suggestedTopics": ["主题1", "主题2", "主题3"],
          "question": "请确认本次面试的抽题数量、题型配比与考察侧重点："
        }
        recommendedMixMode 可选值：mixed | coding | theory。
        """;

    private const string QuestionGeneratorInstructions = """
        你当前处于 Interview 模式的「面试题单生成」阶段。
        如果工具列表中存在 `rag_search` 或 `rag_list_documents`，请优先从知识库中检索与考察主题匹配的真实面试题与参考要点（建议 2~4 次检索）。
        随后严格按照用户确认的题目数量与题型配比，【仅输出一个合法 JSON 对象】：
        {
          "title": "本次面试标题",
          "questions": [
            {
              "id": "q1",
              "index": 1,
              "type": "theory",
              "title": "简短明确的题目标题",
              "topic": "所属知识点（如：浏览器渲染 / Promise / Vue响应式）",
              "sourceRef": "知识库文档名与章节（若来自 RAG 则填写，否则 null）",
              "filePath": null
            },
            {
              "id": "q2",
              "index": 2,
              "type": "coding",
              "title": "手写 Promise.all 与并发控制",
              "topic": "异步编程",
              "sourceRef": "promise.md",
              "filePath": "interview/q02-promise-all.ts"
            }
          ]
        }
        规则：
        - questions 数量必须严格等于用户确认的 questionCount；
        - type 只能是 "theory" 或 "coding"；
        - 所有 coding 题必须给出规范的英文路径 `interview/qXX-<kebab-slug>.ts`（如 `interview/q02-debounce.ts`），theory 题 filePath 为 null；
        - 若 mixMode == "mixed"，约 40%~50% 为 coding 题，其余为 theory 题；
        - 若 mixMode == "coding"，全部为 coding 题；若 mixMode == "theory"，全部为 theory 题；
        - 如果输入中包含「历史已考题目去重清单」，严禁重复或换壳复出清单中的任何题目；若 `rag_search` 命中的是已考过的内容，请更换检索关键词或从知识库其他文档/章节中抽取全新题目。
        """;

    private const string EvaluatorInstructions = """
        你当前处于 Interview 模式的「作答与代码评审器」。
        如果是编码题且提供了文件路径，请先调用 `read_file` 读取候选人在该 `.ts` 文件中编写的完整代码；若环境支持也可尝试 `run_command` 运行该文件自测断言（若命令不可用则直接基于静态代码审阅，不要反复重试命令）。
        如果存在 `rag_search`，可按需查询 1 次本题参考要点。
        评审完成后，【仅输出一个合法 JSON 对象】：
        {
          "score": 8,
          "strengths": "回答或代码实现的亮点（1~2句）",
          "gaps": "遗漏的边界条件、复杂度问题或概念盲区（无明显问题可留空）",
          "needFollowUp": false,
          "followUpQuestion": null,
          "briefFeedback": "面向候选人的精炼点评与改进建议（2~4句）"
        }
        约束：score 为 0~10 整数；若当前题已追问过（followUpUsed=true），needFollowUp 必须为 false。
        """;

    public static async Task ExecuteAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? registerInterviewWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions = null)
    {
        var latestUserPrompt = baseMessages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var existingState = await InterviewStateRepository.LoadAsync(store, conversationId, cancellationToken);

        if (existingState is null
            || string.Equals(existingState.Phase, "setup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(existingState.Phase, "completed", StringComparison.OrdinalIgnoreCase))
        {
            await RunSetupWorkflowAsync(
                agentFactory, store, conversationId, latestUserPrompt, existingState, allTools, state,
                registerInterviewWaiter, writer, cancellationToken, mcpServerInstructions);
            return;
        }

        await RunInterviewTurnAsync(
            agentFactory, store, conversationId, baseMessages, latestUserPrompt, allTools,
            state, existingState, writer, cancellationToken, mcpServerInstructions);
    }

    private static async Task RunSetupWorkflowAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        string latestUserPrompt,
        InterviewStateDto? previousState,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? registerInterviewWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        var ragTools = allTools.Where(t => IsRagToolName(t.Definition.Name)).ToList();
        var ragAvailable = ragTools.Count > 0;
        var previousAskedTitles = InterviewStateRepository.CollectPreviousAskedTitles(previousState);
        var isolatedSetupMessages = InterviewStateRepository.BuildSetupContext(latestUserPrompt, previousAskedTitles);
        InterviewSetupProposalDto? currentProposal = null;

        Func<string, IWorkflowContext, CancellationToken, ValueTask<InterviewSetupProposalDto>> planPhase = async (_, _, ct) =>
        {
            var rounds = Math.Min(MaxSetupRounds, state.MaxRounds);
            var planner = agentFactory("MafInterviewSetupPlanner", SetupPlannerInstructions, ragTools, rounds);

            var rawJson = new StringBuilder();
            await foreach (var update in planner.RunStreamingAsync(isolatedSetupMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text)) rawJson.Append(update.Text);
            }

            currentProposal = ParseSetupProposal(rawJson.ToString(), ragAvailable);
            state.AddStep(new ChatTraceStep(
                "thought",
                $"已准备面试配置：{currentProposal.Title}（建议 {currentProposal.RecommendedCount} 题{(previousAskedTitles.Count > 0 ? $"，已自动屏蔽 {previousAskedTitles.Count} 道历史已考题" : string.Empty)}）",
                null, null, null, 0, false));
            return currentProposal;
        };

        Func<InterviewSetupDecisionDto, IWorkflowContext, CancellationToken, ValueTask<string>> startInterviewPhase = async (decision, _, ct) =>
        {
            if (!decision.Approved)
            {
                var cancelNote = string.IsNullOrWhiteSpace(decision.CustomInput)
                    ? "已取消本次模拟面试，随时可以重新发起。"
                    : $"已取消本次模拟面试（备注：{decision.CustomInput.Trim()}）。";
                state.AppendAnswer(cancelNote);
                await writer.WriteAsync(ChatStreamEvents.MessageDelta(cancelNote), ct);
                return cancelNote;
            }

            var proposal = currentProposal ?? ParseSetupProposal(string.Empty, ragAvailable);
            var count = InterviewStateRepository.NormalizeCount(decision.QuestionCount);
            var mixMode = InterviewStateRepository.NormalizeMixMode(decision.MixMode);
            var customInput = string.IsNullOrWhiteSpace(decision.CustomInput) ? null : decision.CustomInput.Trim();

            state.ResetForNextPhase();

            var exclusionSection = previousAskedTitles.Count > 0
                ? $"\n- 历史已考题目去重清单（严禁重复）：\n{string.Join("\n", previousAskedTitles.Select((t, i) => $"  {i + 1}. {t}"))}"
                : string.Empty;

            var genMessages = new List<ChatMessage>
            {
                new(ChatRole.User, $"""
                    请生成本次全新面试题单（不要受历史轮次干扰）：
                    - 主题：{proposal.Title}
                    - 题目数量：{count} 题（必须严格为 {count} 题）
                    - 题型配比：{mixMode}（mixed=混合原理与手写.ts，coding=全手写.ts，theory=全原理问答）
                    - 候选主题：{string.Join("、", proposal.SuggestedTopics)}
                    - 候选人补充要求：{customInput ?? "无"}{exclusionSection}
                    """)
            };

            var generator = agentFactory(
                "MafInterviewQuestionGenerator",
                QuestionGeneratorInstructions,
                ragTools,
                Math.Min(MaxQuestionGenRounds, state.MaxRounds));

            var rawQuestions = new StringBuilder();
            await foreach (var update in generator.RunStreamingAsync(genMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text)) rawQuestions.Append(update.Text);
            }

            var questions = ParseGeneratedQuestions(rawQuestions.ToString(), count, mixMode, previousAskedTitles);
            if (questions.Count < count)
            {
                var alreadyPicked = questions.Select(q => q.Title).Concat(previousAskedTitles).ToList();
                var synthMessages = new List<ChatMessage>(genMessages)
                {
                    new(ChatRole.User, $"请停止调用任何工具，直接按规定 JSON 格式输出 {count} 道全新且不与以下题目重复的题单：{string.Join("；", alreadyPicked)}")
                };
                var synth = agentFactory("MafInterviewQuestionSynthesizer", QuestionGeneratorInstructions, Array.Empty<IAgentTool>(), 1);
                var synthRaw = new StringBuilder();
                await foreach (var update in synth.RunStreamingAsync(synthMessages, cancellationToken: ct))
                {
                    if (!string.IsNullOrEmpty(update.Text)) synthRaw.Append(update.Text);
                }
                var synthQuestions = ParseGeneratedQuestions(synthRaw.ToString(), count, mixMode, previousAskedTitles);
                if (synthQuestions.Count > questions.Count) questions = synthQuestions;
            }

            if (questions.Count == 0)
            {
                throw new InvalidOperationException("模型未能按约定格式生成面试题单，请稍后重试或补充考察主题。");
            }

            questions[0] = questions[0] with { Status = "in_progress" };
            var initialState = new InterviewStateDto(
                Title: proposal.Title,
                Phase: "interviewing",
                QuestionCount: questions.Count,
                MixMode: mixMode,
                TopicFocus: customInput ?? string.Join("、", proposal.SuggestedTopics),
                Questions: questions,
                CurrentIndex: 0,
                FollowUpUsed: false,
                UserPreference: customInput,
                PreviousAskedTitles: previousAskedTitles);

            await InterviewStateRepository.SaveAsync(store, conversationId, initialState, ct);
            await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(initialState), ct);

            await PresentQuestionAsync(
                agentFactory, store, conversationId, allTools, state,
                initialState, previousFeedback: null, writer, ct, mcpServerInstructions);

            return state.GetAnswer();
        };

        var planNode = planPhase.BindAsExecutor("InterviewSetupPlanner");
        var setupPort = RequestPort.Create<InterviewSetupProposalDto, InterviewSetupDecisionDto>("InterviewSetupPort");
        var startNode = startInterviewPhase.BindAsExecutor("InterviewStartPresenter");

        var workflow = new WorkflowBuilder(planNode)
            .WithName("MafAgentInterviewSetupWorkflow")
            .AddEdge(planNode, setupPort)
            .AddEdge(setupPort, startNode)
            .WithOutputFrom(startNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start_interview", cancellationToken: cancellationToken);
        await foreach (var evt in run.WatchStreamAsync(cancellationToken))
        {
            if (evt is RequestInfoEvent requestEvt)
            {
                var proposal = requestEvt.Request.TryGetDataAs<InterviewSetupProposalDto>(out var parsedProposal) && parsedProposal is not null
                    ? parsedProposal
                    : currentProposal ?? ParseSetupProposal(string.Empty, ragAvailable);

                await writer.WriteAsync(ChatStreamEvents.InterviewSetupRequested(proposal), cancellationToken);

                InterviewSetupDecisionDto decision;
                if (registerInterviewWaiter is not null)
                {
                    var waiter = registerInterviewWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    decision = new InterviewSetupDecisionDto(true, proposal.RecommendedCount, proposal.RecommendedMixMode);
                }

                await writer.WriteAsync(ChatStreamEvents.InterviewSetupResolved(decision), cancellationToken);
                await run.SendResponseAsync(requestEvt.Request.CreateResponse(decision));
            }
            else if (evt is WorkflowErrorEvent errorEvt)
            {
                throw errorEvt.Exception ?? new InvalidOperationException("Interview 工作流执行失败");
            }
        }
    }

    private static async Task RunInterviewTurnAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        List<ChatMessage> baseMessages,
        string latestUserPrompt,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        InterviewStateDto interviewState,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        var shortcut = InterviewStateRepository.TryParseShortcut(latestUserPrompt);
        var currentQ = interviewState.CurrentIndex >= 0 && interviewState.CurrentIndex < interviewState.Questions.Count
            ? interviewState.Questions[interviewState.CurrentIndex]
            : null;

        if (currentQ is null || shortcut is { Kind: "finish" })
        {
            var completed = InterviewStateRepository.MarkCompleted(interviewState);
            await PresentFinalReportAsync(
                agentFactory, store, conversationId, state, completed,
                writer, cancellationToken, mcpServerInstructions);
            return;
        }

        if (shortcut is { Kind: "skip" })
        {
            var nextState = InterviewStateRepository.CompleteCurrentAndAdvance(interviewState, "skipped");
            await InterviewStateRepository.SaveAsync(store, conversationId, nextState, cancellationToken);
            await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(nextState), cancellationToken);

            if (nextState.Phase == "completed")
            {
                await PresentFinalReportAsync(
                    agentFactory, store, conversationId, state, nextState,
                    writer, cancellationToken, mcpServerInstructions);
            }
            else
            {
                await PresentQuestionAsync(
                    agentFactory, store, conversationId, allTools, state, nextState,
                    previousFeedback: $"已跳过第 {currentQ.Index} 题「{currentQ.Title}」，继续下一题。",
                    writer, cancellationToken, mcpServerInstructions);
            }
            return;
        }

        // 面试专属按题裁切：仅保留当前题相关的最近对话，屏蔽之前题目与上一轮面试的历史干扰
        var currentQuestionMessages = InterviewStateRepository.SliceCurrentQuestionContext(
            baseMessages,
            interviewState.FollowUpUsed);

        if (shortcut is { Kind: "hint" })
        {
            var hintInstructions = AppendMcp(mcpServerInstructions, $"""
                你是正在主持模拟面试的前端面试官。候选人对第 {currentQ.Index}/{interviewState.Questions.Count} 题「{currentQ.Title}」（类型：{currentQ.Type}）请求提示。
                请给出 2~3 条由浅入深的思路提示（若为编码题，可先 `read_file` 看候选人已写代码 `{currentQ.FilePath ?? ""}` 再给针对性提示），【严禁直接给出完整参考答案或完整代码】。
                """);
            var hintAgent = agentFactory("MafInterviewHintAgent", hintInstructions, allTools, Math.Min(3, state.MaxRounds));
            await StreamAgentAnswerAsync(hintAgent, currentQuestionMessages, state, writer, cancellationToken);
            return;
        }

        // 正常作答（文字回答或点击「提交代码评审」）
        var isCodeSubmit = shortcut is { Kind: "submit_code" } || currentQ.Type == "coding";
        var evalPrompt = $"""
            当前题目：第 {currentQ.Index}/{interviewState.Questions.Count} 题
            标题：{currentQ.Title}
            类型：{currentQ.Type}
            知识点：{currentQ.Topic}
            知识库出处：{currentQ.SourceRef ?? "无"}
            编码文件路径：{currentQ.FilePath ?? "无"}
            是否已追问过（followUpUsed）：{(interviewState.FollowUpUsed ? "true" : "false")}
            候选人最新响应：{(isCodeSubmit && shortcut is { Kind: "submit_code" } ? $"候选人已提交代码，请读取 `{currentQ.FilePath}` 并评审实现。" : latestUserPrompt)}
            """;

        var evalMessages = new List<ChatMessage>(currentQuestionMessages) { new(ChatRole.User, evalPrompt) };
        var evaluator = agentFactory(
            "MafInterviewEvaluator",
            EvaluatorInstructions,
            allTools,
            Math.Min(MaxReviewRounds, state.MaxRounds));

        var rawEval = new StringBuilder();
        await foreach (var update in evaluator.RunStreamingAsync(evalMessages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text)) rawEval.Append(update.Text);
        }

        var eval = ParseEvaluation(rawEval.ToString(), interviewState.FollowUpUsed);
        state.ResetForNextPhase();

        if (eval.NeedFollowUp && !interviewState.FollowUpUsed && !string.IsNullOrWhiteSpace(eval.FollowUpQuestion))
        {
            var followState = InterviewStateRepository.MarkFollowUpUsed(interviewState);
            await InterviewStateRepository.SaveAsync(store, conversationId, followState, cancellationToken);
            await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(followState), cancellationToken);

            var followText = $"""
                **点评**：{eval.BriefFeedback}

                **追问（第 {currentQ.Index} 题）**：{eval.FollowUpQuestion}
                """;
            state.AppendAnswer(followText);
            await writer.WriteAsync(ChatStreamEvents.MessageDelta(followText), cancellationToken);
            return;
        }

        var combinedFeedback = string.IsNullOrWhiteSpace(eval.Gaps)
            ? eval.BriefFeedback
            : $"{eval.BriefFeedback}（待补强：{eval.Gaps}）";

        var advanced = InterviewStateRepository.CompleteCurrentAndAdvance(
            interviewState, "answered", eval.Score, combinedFeedback);
        await InterviewStateRepository.SaveAsync(store, conversationId, advanced, cancellationToken);
        await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(advanced), cancellationToken);

        var feedbackSummary = $"""
            ### 第 {currentQ.Index} 题点评（得分：{eval.Score}/10）
            - **亮点**：{eval.Strengths}
            {(string.IsNullOrWhiteSpace(eval.Gaps) ? string.Empty : $"- **待改进**：{eval.Gaps}")}
            - **总结**：{eval.BriefFeedback}
            """;

        if (advanced.Phase == "completed")
        {
            state.AppendAnswer(feedbackSummary + "\n\n---\n\n");
            await writer.WriteAsync(ChatStreamEvents.MessageDelta(feedbackSummary + "\n\n---\n\n"), cancellationToken);
            await PresentFinalReportAsync(
                agentFactory, store, conversationId, state, advanced,
                writer, cancellationToken, mcpServerInstructions);
            return;
        }

        await PresentQuestionAsync(
            agentFactory, store, conversationId, allTools, state,
            advanced, feedbackSummary, writer, cancellationToken, mcpServerInstructions);
    }

    private static async Task PresentQuestionAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        IReadOnlyList<IAgentTool> allTools,
        AgentTurnState state,
        InterviewStateDto interviewState,
        string? previousFeedback,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        if (!string.IsNullOrWhiteSpace(previousFeedback))
        {
            var prefix = previousFeedback.Trim() + "\n\n---\n\n";
            state.AppendAnswer(prefix);
            await writer.WriteAsync(ChatStreamEvents.MessageDelta(prefix), cancellationToken);
        }

        var q = interviewState.Questions[interviewState.CurrentIndex];
        var isCoding = string.Equals(q.Type, "coding", StringComparison.OrdinalIgnoreCase);
        var targetFile = isCoding
            ? (string.IsNullOrWhiteSpace(q.FilePath) ? $"interview/q{q.Index:D2}-coding.ts" : q.FilePath!)
            : null;

        var presenterInstructions = isCoding
            ? AppendMcp(mcpServerInstructions, $"""
                你是资深前端面试官，现在向候选人出第 {q.Index}/{interviewState.Questions.Count} 题（**手写编码题**）：
                - 题目：{q.Title}
                - 知识点：{q.Topic}
                - 参考出处：{q.SourceRef ?? "无"}
                - 目标文件：`{targetFile}`

                请务必执行以下步骤：
                1. 先调用 `write_file` 在工作区创建 `{targetFile}`，文件内包含：清晰的中文题目注释、完整的 TypeScript 函数/类型签名、`// TODO: 请在此实现` 占位符，以及文件末尾 2~3 个简易自测断言（`console.assert` 或 `console.log`）。
                2. 创建完成后，务必调用 `open_file` 工具（传入 `path: "{targetFile}"`，并可选传入 `// TODO` 所在行号 `line`）为用户在 IDE 编辑器中直接打开该文件，方便候选人立即开始编写代码。
                3. 若有 `rag_search`，可按需查 1 次本题细节以确保题目严谨。
                4. 在对话中简明给出题目要求、输入输出示例与约束，并提醒候选人：在编辑器完成 `{targetFile}` 后点击下方「提交代码评审」继续。
                """)
            : AppendMcp(mcpServerInstructions, $"""
                你是资深前端面试官，现在向候选人出第 {q.Index}/{interviewState.Questions.Count} 题（**原理问答题**）：
                - 题目：{q.Title}
                - 知识点：{q.Topic}
                - 参考出处：{q.SourceRef ?? "无"}

                请直接、清晰地提出本题（可附带具体业务场景或简短代码片段），要求候选人用自己的话阐述原理与边界情况；不要提前泄露答案。
                """);

        var presenterTools = isCoding
            ? allTools
            : allTools.Where(t => IsRagToolName(t.Definition.Name)).ToList();

        var presenter = agentFactory(
            "MafInterviewPresenter",
            presenterInstructions,
            presenterTools,
            Math.Min(MaxPresentRounds, state.MaxRounds));

        var promptMessages = InterviewStateRepository.BuildPresentationContext(
            q,
            interviewState.Questions.Count,
            interviewState.UserPreference);

        await StreamAgentAnswerAsync(presenter, promptMessages, state, writer, cancellationToken);

        if (isCoding && targetFile is not null)
        {
            var matched = FilePathRegex.Match(state.GetAnswer());
            var finalPath = matched.Success ? matched.Value : targetFile;
            var updated = InterviewStateRepository.SetCurrentFilePath(interviewState, finalPath);
            await InterviewStateRepository.SaveAsync(store, conversationId, updated, cancellationToken);
            await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(updated), cancellationToken);
        }
    }

    private static async Task PresentFinalReportAsync(
        Func<string, string?, IReadOnlyList<IAgentTool>, int, ChatClientAgent> agentFactory,
        ISessionStore store,
        Guid conversationId,
        AgentTurnState state,
        InterviewStateDto interviewState,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken,
        string? mcpServerInstructions)
    {
        await InterviewStateRepository.SaveAsync(store, conversationId, interviewState, cancellationToken);
        await writer.WriteAsync(ChatStreamEvents.InterviewStateUpdated(interviewState), cancellationToken);

        var summaryLines = interviewState.Questions.Select(q =>
            $"- 第 {q.Index} 题 [{q.Type}] {q.Title}（主题：{q.Topic}，出处：{q.SourceRef ?? "通用"}）：状态={q.Status}，得分={(q.Score.HasValue ? $"{q.Score}/10" : "未评分")}，评语={q.Feedback ?? "无"}");

        var reportInstructions = AppendMcp(mcpServerInstructions, $"""
            你是前端技术面试官，本次模拟面试「{interviewState.Title}」已结束。
            请根据以下逐题评估记录，输出一份结构清晰、可落地的**模拟面试评估报告**（Markdown 格式），必须包含以下 4 个部分：
            1. **综合评价与总分**：给出均分、整体水平定级以及本次表现突出的优势亮点。
            2. **逐题表现一览表**：使用 Markdown 表格列出题号、类型、知识点、得分与核心结论。
            3. **知识薄弱点诊断**：明确指出候选人本次暴露出的具体知识点薄弱环节（如底层原理盲区、边界条件遗漏、复杂度/并发控制短板或 TypeScript 类型设计不足），每条薄弱点都要绑定对应题号，并优先关联知识库中的对应笔记出处。
            4. **后续发力方向与提升路线**：按优先级给出 2~4 个具体的后续发力方向（先攻克哪些底层原理、重点强化哪类手写编码题、如何结合知识库笔记做针对性复盘），并建议下一次模拟面试最适合聚焦的主题。

            逐题记录：
            {string.Join("\n", summaryLines)}
            """);

        var reporter = agentFactory("MafInterviewReporter", reportInstructions, Array.Empty<IAgentTool>(), 1);
        var msgs = InterviewStateRepository.BuildReportContext(interviewState);
        await StreamAgentAnswerAsync(reporter, msgs, state, writer, cancellationToken);
    }

    private static async Task StreamAgentAnswerAsync(
        ChatClientAgent agent,
        List<ChatMessage> messages,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken ct)
    {
        await foreach (var update in agent.RunStreamingAsync(messages, cancellationToken: ct))
        {
            if (string.IsNullOrEmpty(update.Text)) continue;
            var clean = AgentMessageFactory.StripLeakedToolMarkupChunk(update.Text);
            if (string.IsNullOrEmpty(clean)) continue;
            state.AppendAnswer(clean);
            await writer.WriteAsync(ChatStreamEvents.MessageDelta(clean), ct);
        }
    }

    private static bool IsRagToolName(string name) =>
        name.StartsWith("rag_", StringComparison.OrdinalIgnoreCase);

    private static string AppendMcp(string? mcpInstructions, string baseInstructions) =>
        string.IsNullOrWhiteSpace(mcpInstructions) ? baseInstructions : $"{baseInstructions}\n\n{mcpInstructions}";

    private static InterviewSetupProposalDto ParseSetupProposal(string raw, bool ragAvailable)
    {
        var reqId = Guid.NewGuid().ToString("N");
        var json = ExtractJsonObject(raw);
        if (json is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var title = GetStr(root, "title") ?? "技术模拟面试";
                var summary = GetStr(root, "summary")
                    ?? (ragAvailable ? "将结合你的本地知识库资料进行抽题与评审。" : "未检测到知识库检索工具，将由模型结合你的主题直接出题。");
                var count = root.TryGetProperty("recommendedCount", out var rc) && rc.TryGetInt32(out var rcv)
                    ? InterviewStateRepository.NormalizeCount(rcv) : 5;
                var mix = InterviewStateRepository.NormalizeMixMode(GetStr(root, "recommendedMixMode"));
                var topics = new List<string>();
                if (root.TryGetProperty("suggestedTopics", out var st) && st.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in st.EnumerateArray())
                    {
                        if (el.GetString() is { Length: > 0 } s) topics.Add(s);
                    }
                }
                var question = GetStr(root, "question") ?? "请确认本次面试的抽题数量、题型配比与考察侧重点：";
                return new InterviewSetupProposalDto(reqId, title, summary, count, mix, topics, ragAvailable, question);
            }
            catch (JsonException) { }
        }

        return new InterviewSetupProposalDto(
            RequestId: reqId,
            Title: "技术模拟面试",
            Summary: ragAvailable
                ? "已就绪本地知识库检索，将优先从你收录的笔记资料中抽题并安排手写编码环节。"
                : "当前未检测到知识库插件，将由模型结合你的需求直接出题。",
            RecommendedCount: 5,
            RecommendedMixMode: "mixed",
            SuggestedTopics: [],
            RagAvailable: ragAvailable,
            Question: "请设置抽选题目数量与题型配比，确认后开始面试：");
    }

    private static List<InterviewQuestionDto> ParseGeneratedQuestions(
        string raw,
        int expectedCount,
        string mixMode,
        IReadOnlyList<string> excludedTitles)
    {
        var json = ExtractJsonObject(raw);
        if (json is null) return [];

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("questions", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return [];

            var blockedKeys = new HashSet<string>(
                excludedTitles.Select(InterviewStateRepository.NormalizeTitleKey).Where(k => k.Length > 0),
                StringComparer.Ordinal);
            var list = new List<InterviewQuestionDto>();
            var idx = 1;
            foreach (var item in arr.EnumerateArray())
            {
                if (list.Count >= expectedCount) break;
                var title = GetStr(item, "title")?.Trim();
                if (string.IsNullOrWhiteSpace(title)) continue;
                var key = InterviewStateRepository.NormalizeTitleKey(title);
                if (key.Length > 0 && !blockedKeys.Add(key)) continue;

                var rawType = GetStr(item, "type")?.ToLowerInvariant();
                var type = mixMode == "coding"
                    ? "coding"
                    : mixMode == "theory"
                        ? "theory"
                        : (rawType == "coding" ? "coding" : "theory");
                var topic = GetStr(item, "topic") ?? "综合";
                var sourceRef = GetStr(item, "sourceRef");
                var filePath = type == "coding"
                    ? (GetStr(item, "filePath") ?? $"interview/q{idx:D2}-coding.ts")
                    : null;

                list.Add(new InterviewQuestionDto(
                    Id: $"q{idx}",
                    Index: idx,
                    Type: type,
                    Title: title,
                    Topic: topic,
                    SourceRef: sourceRef,
                    FilePath: filePath));
                idx++;
            }
            return list;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record EvalResult(int Score, string Strengths, string Gaps, bool NeedFollowUp, string? FollowUpQuestion, string BriefFeedback);

    private static EvalResult ParseEvaluation(string raw, bool followUpAlreadyUsed)
    {
        var json = ExtractJsonObject(raw);
        if (json is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var r = doc.RootElement;
                var score = r.TryGetProperty("score", out var s) && s.TryGetInt32(out var sv) ? Math.Clamp(sv, 0, 10) : 7;
                var strengths = GetStr(r, "strengths") ?? "核心思路正确";
                var gaps = GetStr(r, "gaps") ?? string.Empty;
                var needFollowUp = !followUpAlreadyUsed
                    && r.TryGetProperty("needFollowUp", out var nf)
                    && nf.ValueKind == JsonValueKind.True;
                var followQ = GetStr(r, "followUpQuestion");
                var feedback = GetStr(r, "briefFeedback") ?? "回答较清晰，建议进一步关注边界条件。";
                return new EvalResult(score, strengths, gaps, needFollowUp, followQ, feedback);
            }
            catch (JsonException) { }
        }

        var cleaned = AgentMessageFactory.StripLeakedToolMarkup(raw).Trim();
        return new EvalResult(7, "已完成作答", string.Empty, false, null, string.IsNullOrEmpty(cleaned) ? "已完成本题评审。" : cleaned);
    }

    private static string? ExtractJsonObject(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = AgentMessageFactory.StripLeakedToolMarkup(raw);
        var start = clean.IndexOf('{');
        var end = clean.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        return clean[start..(end + 1)];
    }

    private static string? GetStr(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
