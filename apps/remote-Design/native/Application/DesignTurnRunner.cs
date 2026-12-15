using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Maf.Design.Domain;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Application;

public interface IAiClientProvider
{
    IChatClient CreateClient(AiConfig config);
    ProviderAdapter ResolveAdapter(string? endpoint, string? modelId);
}

/// <summary>
/// 基于 Microsoft Agent Framework (<see cref="ChatClientAgent"/> + <see cref="WorkflowBuilder"/>) 的 OpenPencil 画布回合执行器：
/// - <c>mode = "agent"</c>：标准自主绘制模式；
/// - <c>mode = "plan"</c>：基于 MAF Workflows 与 <see cref="RequestPort"/> 的「只读画布审计与视觉方案规划 → Human-in-the-Loop 确认（支持附加自定义设计指令） → 画布绘制与自检」工作流。
/// 手写循环原理对照版保留在 <see cref="Classic.ClassicDesignTurnRunner"/>（运行时未启用）。
/// </summary>
public sealed class DesignTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IClientToolBroker clientToolBroker,
    ILogger<DesignTurnRunner> logger)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;
    public const int MaxPlannerRounds = 12;
    public const int MaxIdleRounds = 3;
    private const int MaxToolResultChars = 12_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions LooseJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedDesignTurn turn,
        string connectionId,
        int? requestedMaxRounds = null,
        string? mode = null,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int? requestedMaxContextTokens = null)
    {
        var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        var isPlanMode = string.Equals(mode, "plan", StringComparison.OrdinalIgnoreCase);
        var producer = ProduceAsync(
            turn,
            connectionId,
            requestedMaxRounds,
            requestedMaxContextTokens,
            isPlanMode,
            registerPlanWaiter,
            channel.Writer,
            cancellationToken);

        await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return evt;
        }

        await producer;
    }

    private async Task ProduceAsync(
        PreparedDesignTurn turn,
        string connectionId,
        int? requestedMaxRounds,
        int? requestedMaxContextTokens,
        bool isPlanMode,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var maxRounds = requestedMaxRounds is > 0
                ? Math.Min(requestedMaxRounds.Value, MaxRoundsCeiling)
                : DefaultMaxRounds;

            var config = aiSettings.Current;
            var rawClient = clientProvider.CreateClient(config);
            var model = config.ModelId;
            var adapter = clientProvider.ResolveAdapter(config.Endpoint, model);
            var effectiveBudget = requestedMaxContextTokens is > 0
                ? requestedMaxContextTokens
                : adapter.InputTokenBudget is > 0
                    ? adapter.InputTokenBudget
                    : null;
            var state = new TurnExecutionState(adapter, effectiveBudget, maxRounds);

            var activeTools = clientToolBroker.Resolve(connectionId, turn.CanvasId).ToList();
            var trimmed = DesignContextWindow.Trim(BuildMessages(turn.Messages), effectiveBudget);
            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, effectiveBudget, trimmed.DroppedMessages),
                cancellationToken);

            var stopwatch = Stopwatch.StartNew();

            if (isPlanMode)
            {
                await ExecutePlanWorkflowAsync(
                    rawClient,
                    trimmed.Messages,
                    activeTools,
                    state,
                    registerPlanWaiter,
                    writer,
                    cancellationToken);
            }
            else
            {
                var agent = CreateChatClientAgent(
                    "MafDesignAgent",
                    instructions: null,
                    rawClient,
                    activeTools,
                    maxRounds,
                    state,
                    writer);

                await foreach (var update in agent.RunStreamingAsync(trimmed.Messages, cancellationToken: cancellationToken))
                {
                    if (!string.IsNullOrEmpty(update.Text))
                    {
                        state.Answer.Append(update.Text);
                        await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
                    }
                }
            }

            stopwatch.Stop();
            if (!state.AbortedWithError)
            {
                await writer.WriteAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
            var persistError = await TryPersistAsync(new DesignTurnPersistRecord(
                turn.ConversationId,
                turn.CanvasId,
                model,
                question?.Text ?? string.Empty,
                state.Answer.ToString(),
                state.Steps,
                state.TotalUsage.IsEmpty ? null : state.TotalUsage,
                question?.Attachments), cancellationToken);

            if (persistError is not null)
            {
                await writer.WriteAsync(ChatStreamEvents.Error("database_error", persistError), cancellationToken);
            }
            else
            {
                await writer.WriteAsync(ChatStreamEvents.ConversationsChanged(), cancellationToken);
            }
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private async Task ExecutePlanWorkflowAsync(
        IChatClient rawClient,
        List<ChatMessage> baseMessages,
        List<IClientTool> allTools,
        TurnExecutionState state,
        Func<string, TaskCompletionSource<PlanDecisionDto>>? registerPlanWaiter,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var readOnlyTools = allTools.Where(t => IsReadOnlyDesignTool(t.Definition.Name)).ToList();
        PlanProposalDto? currentProposal = null;

        Func<string, IWorkflowContext, CancellationToken, ValueTask<PlanProposalDto>> planPhase = async (_, _, ct) =>
        {
            var plannerRounds = Math.Min(MaxPlannerRounds, state.MaxRounds);
            var plannerAgent = CreateChatClientAgent(
                "MafDesignPlannerAgent",
                PlannerSystemInstructions,
                rawClient,
                readOnlyTools,
                plannerRounds,
                state,
                writer);

            var rawPlanJson = new StringBuilder();
            await foreach (var update in plannerAgent.RunStreamingAsync(baseMessages, cancellationToken: ct))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    rawPlanJson.Append(update.Text);
                }
            }

            currentProposal = ParsePlanProposal(rawPlanJson.ToString());
            state.Steps.Add(new ChatTraceStep(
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
            var executorAgent = CreateChatClientAgent(
                "MafDesignExecutorAgent",
                ExecutorSystemInstructions,
                rawClient,
                allTools,
                state.MaxRounds,
                state,
                writer);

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

    private ChatClientAgent CreateChatClientAgent(
        string agentName,
        string? instructions,
        IChatClient rawClient,
        IReadOnlyList<IClientTool> tools,
        int maxRounds,
        TurnExecutionState state,
        ChannelWriter<ChatStreamEvent> writer)
    {
        var wrappedTools = tools
            .Select(t => (AITool)new InvocableClientAIFunction(t, state, writer, logger))
            .ToList();

        var adapterClient = new TracingStreamChatClient(rawClient, state, writer);
        var pipelineClient = new ChatClientBuilder(adapterClient)
            .UseFunctionInvocation(loggerFactory: null, configure: fic =>
            {
                fic.MaximumIterationsPerRequest = maxRounds;
                fic.AllowConcurrentInvocation = false;
            })
            .Build();

        return new ChatClientAgent(
            pipelineClient,
            new ChatClientAgentOptions
            {
                Name = agentName,
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions
                {
                    Instructions = instructions,
                    MaxOutputTokens = state.Adapter.MaxOutputTokens,
                    Tools = wrappedTools.Count > 0 ? wrappedTools : null
                }
            });
    }

    internal static bool IsReadOnlyDesignTool(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.Contains("create") || lower.Contains("update") || lower.Contains("delete")
            || lower.Contains("remove") || lower.Contains("add_page") || lower.Contains("rename")
            || lower.Contains("draw") || lower.Contains("batch") || lower.Contains("write"))
        {
            return false;
        }
        return true;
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

    private const string PlannerSystemInstructions = """
        你当前处于 OpenPencil 设计助手的 Plan（规划）阶段，仅挂载了只读探查工具（如读取节点、语义色板与风格指南），严禁尝试增删改节点。
        请先按需读取当前画布状态与设计风格指南，随后【仅输出一个合法的 JSON 对象】（不要输出多余文字），格式严格如下：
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

    private sealed record RawPlanSchema(
        string? Title,
        string? Summary,
        List<RawPlanStep>? Steps,
        string? Question,
        List<RawPlanOption>? Options);

    private sealed record RawPlanStep(string? Id, string? Title, string? Description);
    private sealed record RawPlanOption(string? Id, string? Label, string? Description, bool? Recommended);

    private async Task<string?> TryPersistAsync(DesignTurnPersistRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist design turn for {ConversationId}", record.ConversationId);
            return "回复已生成，但写入本地数据库失败";
        }
    }

    internal static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    internal static List<ChatMessage> BuildMessages(IReadOnlyList<TurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    private static List<AIContent> BuildContents(TurnMessage message)
    {
        var contents = new List<AIContent>(1 + (message.Attachments?.Count ?? 0));
        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            contents.Add(new TextContent(message.Text));
        }

        if (message.Attachments is { Count: > 0 })
        {
            foreach (var attachment in message.Attachments)
            {
                if (attachment.TryDecode() is { Length: > 0 } bytes)
                {
                    contents.Add(new DataContent(bytes, attachment.MediaType));
                }
            }
        }

        if (contents.Count == 0)
        {
            contents.Add(new TextContent(string.Empty));
        }

        return contents;
    }

    private static ChatMessage BuildSyntheticToolImageMessage(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var contents = new List<AIContent>(attachments.Count + 1)
        {
            new TextContent($"{toolName} 返回的画布预览图片：")
        };

        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (attachment.TryDecode() is { Length: > 0 } bytes)
            {
                contents.Add(new DataContent(bytes, attachment.MediaType));
            }
        }

        return new ChatMessage(ChatRole.User, contents)
        {
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [DesignContextWindow.SyntheticImageFlag] = true
            }
        };
    }

    internal sealed class TurnExecutionState(
        ProviderAdapter adapter,
        int? inputTokenBudget,
        int maxRounds)
    {
        public ProviderAdapter Adapter { get; } = adapter;
        public int? InputTokenBudget { get; } = inputTokenBudget;
        public int MaxRounds { get; } = maxRounds;
        public int Round { get; set; }
        public int ConsecutiveFailedTools { get; set; }
        public bool AbortedWithError { get; set; }
        public StringBuilder Answer { get; } = new();
        public List<ChatTraceStep> Steps { get; } = [];
        public TokenUsage TotalUsage { get; set; } = TokenUsage.Zero;
        public ConcurrentDictionary<string, ChatMessage> ToolImagesByCallId { get; } = new(StringComparer.Ordinal);

        public void ResetRoundCountersForNextPhase()
        {
            Round = 0;
            ConsecutiveFailedTools = 0;
        }
    }

    private sealed class InvocableClientAIFunction(
        IClientTool clientTool,
        TurnExecutionState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger) : AIFunction
    {
        public override string Name => clientTool.Definition.Name;
        public override string Description => clientTool.Definition.Description;
        public override JsonElement JsonSchema => clientTool.Parameters;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var ctx = FunctionInvokingChatClient.CurrentContext;
            var callId = ctx?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var dict = arguments.Count > 0
                    ? arguments.ToDictionary(kv => kv.Key, kv => kv.Value)
                    : null;
                var outcome = await clientTool.InvokeAsync(callId, dict, cancellationToken);
                var resultText = Clip(outcome.Result);

                if (outcome.Attachments is { Count: > 0 })
                {
                    state.ToolImagesByCallId[callId] = BuildSyntheticToolImageMessage(Name, outcome.Attachments);
                }

                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, outcome.Failed), cancellationToken);
                state.Steps.Add(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, outcome.Failed));

                state.ConsecutiveFailedTools = outcome.Failed ? state.ConsecutiveFailedTools + 1 : 0;
                if (state.ConsecutiveFailedTools >= MaxIdleRounds)
                {
                    state.AbortedWithError = true;
                    if (ctx is not null) ctx.Terminate = true;
                    await writer.WriteAsync(
                        ChatStreamEvents.Error("tool_stuck", $"连续 {MaxIdleRounds} 次画布工具调用失败，本轮已中止"),
                        cancellationToken);
                }

                return resultText;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Design tool {ToolName} failed", Name);
                var resultText = Clip(ex.Message);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, true), cancellationToken);
                state.Steps.Add(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, true));
                return resultText;
            }
        }
    }

    private sealed class TracingStreamChatClient(
        IChatClient innerClient,
        TurnExecutionState state,
        ChannelWriter<ChatStreamEvent> writer) : DelegatingChatClient(innerClient)
    {
        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var round = state.Round++;
            var expanded = InjectToolScreenshots(messages, state);
            var trimmed = DesignContextWindow.Trim(expanded, state.InputTokenBudget).Messages;
            if (state.InputTokenBudget is > 0)
            {
                var estimated = TokenEstimator.Estimate(trimmed);
                if (estimated > state.InputTokenBudget.Value)
                {
                    state.AbortedWithError = true;
                    await writer.WriteAsync(
                        ChatStreamEvents.Error("context_budget_exceeded", $"本轮上下文约 {estimated} token，超出你设置的 {state.InputTokenBudget.Value} 预算上限"),
                        cancellationToken);
                    yield break;
                }
            }

            var thought = new StringBuilder();
            var thoughtStarted = false;
            TokenUsage? roundUsage = null;

            await foreach (var update in InnerClient.GetStreamingResponseAsync(trimmed, options, cancellationToken))
            {
                foreach (var part in update.Contents)
                {
                    if (part is TextReasoningContent reasoningPart && !string.IsNullOrEmpty(reasoningPart.Text))
                    {
                        thought.Append(reasoningPart.Text);
                        await writer.WriteAsync(
                            thoughtStarted
                                ? ChatStreamEvents.ThoughtDelta(reasoningPart.Text)
                                : ChatStreamEvents.ThoughtStart(reasoningPart.Text),
                            cancellationToken);
                        thoughtStarted = true;
                    }
                    else if (part is UsageContent { Details: { } details })
                    {
                        roundUsage = new TokenUsage(
                            (int)(details.InputTokenCount ?? 0),
                            (int)(details.OutputTokenCount ?? 0),
                            (int)(details.CachedInputTokenCount ?? 0),
                            (int)(details.ReasoningTokenCount ?? 0));
                    }
                }

                yield return update;
            }

            if (thought.Length > 0)
            {
                state.Steps.Add(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
            }

            if (roundUsage is not null)
            {
                state.TotalUsage = state.TotalUsage.Add(roundUsage);
                await writer.WriteAsync(ChatStreamEvents.Usage(round, roundUsage), cancellationToken);
            }
        }

        private static List<ChatMessage> InjectToolScreenshots(IEnumerable<ChatMessage> source, TurnExecutionState state)
        {
            var result = new List<ChatMessage>();
            foreach (var msg in source)
            {
                result.Add(msg);
                if (msg.Role != ChatRole.Tool || state.ToolImagesByCallId.IsEmpty)
                {
                    continue;
                }

                foreach (var content in msg.Contents)
                {
                    if (content is FunctionResultContent fnRes
                        && !string.IsNullOrEmpty(fnRes.CallId)
                        && state.ToolImagesByCallId.TryGetValue(fnRes.CallId, out var syntheticImg))
                    {
                        result.Add(syntheticImg);
                    }
                }
            }

            return result;
        }
    }
}
