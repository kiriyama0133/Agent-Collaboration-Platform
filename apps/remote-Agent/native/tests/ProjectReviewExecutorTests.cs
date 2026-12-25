using System.Runtime.CompilerServices;
using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Shared;
using Maf.Agent.Application.Executors.Shared.Contracts;
using Maf.Agent.Application.Services;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Maf.Agent.Infrastructure.Workflows.Maf;
using Microsoft.Extensions.AI;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class ProjectReviewExecutorTests
{
    [Fact]
    public void CodeChangeInspector_DetectsSuccessfulWritesAndIgnoresReadsOrFailedWrites()
    {
        var steps = new List<ChatTraceStep>
        {
            new("tool", null, "read_file", JsonSerializer.SerializeToElement(new { path = "src/a.ts" }), "ok", 5, false),
            new("tool", null, "rag_search", JsonSerializer.SerializeToElement(new { query = "clean arch" }), "ok", 8, false),
            new("tool", null, "write_file", JsonSerializer.SerializeToElement(new { path = "src/failed.ts" }), "err", 3, true),
            new("tool", null, "edit_file", JsonSerializer.SerializeToElement(new { filePath = "src/service.ts" }), "ok", 12, false),
            new("tool", null, "write_file", JsonSerializer.SerializeToElement(new { path = "src/new.ts" }), "ok", 10, false),
            new("tool", null, "edit_file", JsonSerializer.SerializeToElement(new { filePath = "src/service.ts" }), "ok", 9, false)
        };

        var summary = CodeChangeInspector.Inspect(steps);
        Assert.True(summary.HasCodeChanges);
        Assert.Equal(["edit_file", "write_file"], summary.WriteToolsUsed);
        Assert.Equal(["src/service.ts", "src/new.ts"], summary.ModifiedFiles);

        var readOnlySummary = CodeChangeInspector.Inspect(steps.Take(3).ToList());
        Assert.False(readOnlySummary.HasCodeChanges);
        Assert.Empty(readOnlySummary.ModifiedFiles);
    }

    [Fact]
    public async Task ProjectReviewExecutor_StreamsSectionHeaderAndReviewText_Statelessly()
    {
        var runner = new RecordingAgentRunner(["架构边界清晰，无冗余代码。"]);
        var publisher = new RecordingEventPublisher();
        var executor = new ProjectReviewExecutor(runner, publisher);
        var wfContext = new MafExecutorAdapter().CreateStandaloneContext();

        var input = new ProjectReviewInput(
            OriginalGoal: "遵循 Clean Architecture 重构 Service",
            ExecutionSummary: "已拆分 Service 与 Repository",
            ModifiedFiles: ["Application/Services/OrderService.cs"],
            Tools: [],
            MaxRounds: 20);

        var output = await executor.ExecuteAsync(input, wfContext, CancellationToken.None);

        Assert.True(output.Executed);
        Assert.Contains("### 结构与模式收尾审视", output.ReviewText);
        Assert.Contains("架构边界清晰，无冗余代码。", output.ReviewText);
        Assert.Single(runner.Requests);
        Assert.Equal("MafProjectReviewAgent", runner.Requests[0].AgentName);
        Assert.Equal(ProjectReviewExecutor.MaxReviewRounds, runner.Requests[0].MaxRounds);
        Assert.Contains("OrderService.cs", runner.Requests[0].Messages[0].Text ?? string.Empty);
        Assert.Equal(2, publisher.Events.Count);
        Assert.All(publisher.Events, e => Assert.Equal("message_delta", e.Event));
    }

    [Fact]
    public async Task DirectAgentWorkflowStrategy_SkipsReviewWhenNoCodeChanges_AndTriggersWhenWriteOccurs()
    {
        var adapter = new MafExecutorAdapter();
        var strategy = new DirectAgentWorkflowStrategy(adapter);

        // 1. 纯问答（无写操作）→ 只调用 1 次 AgentRunner，不触发审视
        var runnerReadOnly = new RecordingAgentRunner(["纯文本解答"]);
        var publisherReadOnly = new RecordingEventPublisher();
        var stateReadOnly = new AgentTurnState(new ProviderAdapter("test", false, null, null), null, 10);
        await strategy.ExecuteAsync(CreateWorkflowContext(stateReadOnly, runnerReadOnly, publisherReadOnly), CancellationToken.None);

        Assert.Single(runnerReadOnly.Requests);
        Assert.Equal("纯文本解答", stateReadOnly.GetAnswer());

        // 2. 本回合发生成功写操作 → 自动触发第 2 次审视调用
        var stateWithWrite = new AgentTurnState(new ProviderAdapter("test", false, null, null), null, 10);
        var runnerWithWrite = new RecordingAgentRunner(
            ["已完成代码修改。", "审视通过：符合无状态与分层规范。"],
            onFirstCall: () => stateWithWrite.AddStep(new ChatTraceStep(
                "tool", null, "edit_file",
                JsonSerializer.SerializeToElement(new { path = "Application/Services/Demo.cs" }),
                "ok", 10, false)));
        var publisherWithWrite = new RecordingEventPublisher();

        await strategy.ExecuteAsync(CreateWorkflowContext(stateWithWrite, runnerWithWrite, publisherWithWrite), CancellationToken.None);

        Assert.Equal(2, runnerWithWrite.Requests.Count);
        Assert.Equal("MafRemoteAgent", runnerWithWrite.Requests[0].AgentName);
        Assert.Equal("MafProjectReviewAgent", runnerWithWrite.Requests[1].AgentName);
        Assert.Contains("已完成代码修改。", stateWithWrite.GetAnswer());
        Assert.Contains("审视通过：符合无状态与分层规范。", stateWithWrite.GetAnswer());
    }

    [Fact]
    public async Task AgentPlanWorkflow_RoutesToSharedReviewNodeOnlyWhenExecutionWritesCode()
    {
        var parser = new LlmStructuredOutputParser();
        var validator = new PlanProposalValidator();
        var adapter = new MafExecutorAdapter();
        var workflow = new AgentPlanWorkflow(parser, validator, adapter);

        const string planJson = """
            {
              "title": "重构模块",
              "summary": "拆分为无状态执行器",
              "steps": [{ "id": "s1", "title": "实现执行器", "description": "编写 Executor" }],
              "question": "是否批准？",
              "options": [{ "id": "opt1", "label": "批准执行", "description": "开始修改", "recommended": true }]
            }
            """;

        // 1. 批准执行 + 发生代码写操作 → Planner -> Executor -> ProjectReviewExecutor（共 3 次 Agent 调用）
        var stateWrite = new AgentTurnState(new ProviderAdapter("test", false, null, null), null, 15);
        var runnerWrite = new RecordingAgentRunner(
            [planJson, "已按计划修改文件。", "收尾审视完成：结构清晰。"],
            onSecondCall: () => stateWrite.AddStep(new ChatTraceStep(
                "tool", null, "write_file",
                JsonSerializer.SerializeToElement(new { path = "Application/Executors/Shared/Demo.cs" }),
                "ok", 15, false)));
        var publisherWrite = new RecordingEventPublisher();

        await workflow.ExecuteAsync(CreateWorkflowContext(stateWrite, runnerWrite, publisherWrite), CancellationToken.None);

        Assert.Equal(3, runnerWrite.Requests.Count);
        Assert.Equal("MafPlannerAgent", runnerWrite.Requests[0].AgentName);
        Assert.Equal("MafExecutorAgent", runnerWrite.Requests[1].AgentName);
        Assert.Equal("MafProjectReviewAgent", runnerWrite.Requests[2].AgentName);
        Assert.Contains("收尾审视完成：结构清晰。", stateWrite.GetAnswer());

        // 2. 批准执行但未发生写操作 → 只跑 Planner -> Executor（共 2 次 Agent 调用），跳过 Review
        var stateNoWrite = new AgentTurnState(new ProviderAdapter("test", false, null, null), null, 15);
        var runnerNoWrite = new RecordingAgentRunner([planJson, "仅做分析，未改动文件。"]);
        var publisherNoWrite = new RecordingEventPublisher();

        await workflow.ExecuteAsync(CreateWorkflowContext(stateNoWrite, runnerNoWrite, publisherNoWrite), CancellationToken.None);

        Assert.Equal(2, runnerNoWrite.Requests.Count);
        Assert.DoesNotContain(runnerNoWrite.Requests, r => r.AgentName == "MafProjectReviewAgent");
    }

    private static AgentWorkflowContext CreateWorkflowContext(
        AgentTurnState state,
        IAgentRunner runner,
        IChatEventPublisher publisher) => new(
        Turn: new PreparedAgentTurn(
            Guid.NewGuid(),
            "proj-review",
            "重构测试",
            "gpt-4o",
            [new TurnMessage("user", "请按 Clean Architecture 重构代码")]),
        BaseMessages: [new ChatMessage(ChatRole.User, "请按 Clean Architecture 重构代码")],
        Tools: [],
        McpServerInstructions: null,
        State: state,
        AgentRunner: runner,
        EventPublisher: publisher,
        Waiters: new AgentWorkflowWaiters());

    private sealed class RecordingAgentRunner(
        string[] responses,
        Action? onFirstCall = null,
        Action? onSecondCall = null) : IAgentRunner
    {
        private int _index;
        public List<AgentRunRequest> Requests { get; } = [];

        public async IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _index);
            Requests.Add(request);
            if (call == 1) onFirstCall?.Invoke();
            if (call == 2) onSecondCall?.Invoke();
            await Task.Yield();
            var text = call - 1 < responses.Length ? responses[call - 1] : string.Empty;
            if (!string.IsNullOrEmpty(text))
            {
                yield return new AgentRunUpdate(text);
            }
        }
    }

    private sealed class RecordingEventPublisher : IChatEventPublisher
    {
        public List<ChatStreamEvent> Events { get; } = [];
        public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        {
            Events.Add(chatEvent);
            return ValueTask.CompletedTask;
        }
    }
}
