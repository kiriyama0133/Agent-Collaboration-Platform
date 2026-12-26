using System.Runtime.CompilerServices;
using Maf.Design.Application;
using Maf.Design.Application.Executors;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Services;
using Maf.Design.Domain;
using Maf.Design.Infrastructure;
using Microsoft.Extensions.AI;
using Xunit;

namespace Maf.Design.Tests;

public sealed class DesignPlanExecutorTests
{
    private const string SamplePlanJson = """
        {
          "title": "SaaS 控制台设计系统与页面",
          "summary": "先建立深绿极简色卡与基础组件，再绘制概览首页与设置页",
          "steps": [
            { "id": "1", "title": "建立色卡与基础组件", "description": "Primary #004635、Button/Card/Input 组件" },
            { "id": "2", "title": "绘制概览首页与设置页", "description": "复用基础组件与 Auto Layout" },
            { "id": "3", "title": "布局审计", "description": "运行 check_layout 修复对齐" }
          ],
          "question": "确认采用该视觉方向？",
          "options": [
            { "id": "opt_1", "label": "深绿极简", "description": "高对比度专业感", "recommended": true }
          ]
        }
        """;

    [Fact]
    public async Task StitchExecutors_RunIndependentlyAndPassHandoffContext()
    {
        var runner = new RecordingDesignAgentRunner(
            SamplePlanJson,
            "已绘制色卡 #004635 与组件 Button(comp_btn_1)、Card(comp_card_1)。",
            "已复用 comp_btn_1 绘制首页(page_home)与设置页(page_settings)。",
            "布局审计通过：0 重叠，0 截断。");
        var publisher = new RecordingEventPublisher();
        var validator = new DesignPlanValidator();
        var baseMessages = new List<ChatMessage> { new(ChatRole.User, "设计一个 SaaS 控制台和设置页") };

        var plan = await new BuildDesignPlanExecutor(runner, new LlmDesignPlanParser(), validator)
            .ExecuteAsync(new BuildDesignPlanInput(baseMessages, [], 10), CancellationToken.None);
        Assert.Equal("SaaS 控制台设计系统与页面", plan.Title);
        Assert.Equal(3, plan.Steps.Count);

        var decision = new PlanDecisionDto(true, "opt_1", "深绿极简", "圆角 12px");
        var foundation = await new DesignFoundationExecutor(runner, validator, publisher)
            .ExecuteAsync(new DesignFoundationInput(plan, decision, baseMessages, [], 10), CancellationToken.None);
        Assert.True(foundation.Approved);
        Assert.Contains("阶段 1/3", foundation.FoundationSummary);
        Assert.Contains("comp_btn_1", foundation.FoundationSummary);

        var pages = await new DesignPagesExecutor(runner, validator, publisher)
            .ExecuteAsync(new DesignPagesInput(plan, decision, foundation.FoundationSummary, baseMessages, [], 10), CancellationToken.None);
        Assert.Contains("阶段 2/3", pages.PagesSummary);
        Assert.Contains("comp_btn_1", runner.Requests[2].Messages[^1].Text ?? string.Empty);

        var audit = await new DesignLayoutAuditExecutor(runner, validator, publisher)
            .ExecuteAsync(new DesignLayoutAuditInput(plan, foundation.FoundationSummary, pages.PagesSummary, [], 20), CancellationToken.None);
        Assert.True(audit.Executed);
        Assert.Contains("阶段 3/3", audit.AuditSummary);
        Assert.Equal(DesignLayoutAuditExecutor.MaxAuditRounds, runner.Requests[3].MaxRounds);
        Assert.Contains("page_settings", runner.Requests[3].Messages[0].Text ?? string.Empty);
    }

    [Fact]
    public async Task DesignPlanWorkflow_ExecutesFullStitchFourStagePipelineWhenApproved()
    {
        var runner = new RecordingDesignAgentRunner(
            SamplePlanJson,
            "色卡 #004635 + 基础组件 Button(c1) 已完成。",
            "主页面与设置页绘制完成。",
            "全部页面布局审计完成。");
        var publisher = new RecordingEventPublisher();
        var state = new DesignTurnState(new ProviderAdapter("test", false, null, null), null, 20);
        var workflow = new DesignPlanWorkflow(new LlmDesignPlanParser(), new DesignPlanValidator());

        var ctx = new DesignWorkflowContext(
            Turn: new PreparedDesignTurn(Guid.NewGuid(), "canvas-1", "设计会话", "gpt-4o", [new TurnMessage("user", "画一个后台系统")]),
            BaseMessages: [new ChatMessage(ChatRole.User, "画一个后台系统")],
            CanvasTools: [],
            State: state,
            AgentRunner: runner,
            EventPublisher: publisher,
            RegisterPlanWaiter: null);

        await workflow.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(4, runner.Requests.Count);
        Assert.Equal("MafDesignPlannerAgent", runner.Requests[0].AgentName);
        Assert.Equal("MafDesignFoundationAgent", runner.Requests[1].AgentName);
        Assert.Equal("MafDesignPagesAgent", runner.Requests[2].AgentName);
        Assert.Equal("MafDesignAuditAgent", runner.Requests[3].AgentName);

        var fullAnswer = state.GetAnswer();
        Assert.Contains("阶段 1/3", fullAnswer);
        Assert.Contains("阶段 2/3", fullAnswer);
        Assert.Contains("阶段 3/3", fullAnswer);
    }

    [Fact]
    public async Task DesignPlanWorkflow_StopsAfterCancelWithoutRunningPagesOrAudit()
    {
        var runner = new RecordingDesignAgentRunner(SamplePlanJson);
        var publisher = new RecordingEventPublisher();
        var state = new DesignTurnState(new ProviderAdapter("test", false, null, null), null, 20);
        var workflow = new DesignPlanWorkflow(new LlmDesignPlanParser(), new DesignPlanValidator());

        var ctx = new DesignWorkflowContext(
            Turn: new PreparedDesignTurn(Guid.NewGuid(), "canvas-1", "设计会话", "gpt-4o", [new TurnMessage("user", "画一个后台系统")]),
            BaseMessages: [new ChatMessage(ChatRole.User, "画一个后台系统")],
            CanvasTools: [],
            State: state,
            AgentRunner: runner,
            EventPublisher: publisher,
            RegisterPlanWaiter: _ =>
            {
                var tcs = new TaskCompletionSource<PlanDecisionDto>();
                tcs.SetResult(new PlanDecisionDto(false, null, null, "先不画了"));
                return tcs;
            });

        await workflow.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Single(runner.Requests);
        Assert.Equal("MafDesignPlannerAgent", runner.Requests[0].AgentName);
        Assert.Contains("已取消本次设计计划", state.GetAnswer());
    }

    [Fact]
    public async Task DirectDesignWorkflowStrategy_InjectsDesignSystemFirstInstructions()
    {
        var runner = new RecordingDesignAgentRunner("已建立色卡并完成页面绘制。");
        var publisher = new RecordingEventPublisher();
        var state = new DesignTurnState(new ProviderAdapter("test", false, null, null), null, 15);
        var strategy = new DirectDesignWorkflowStrategy();

        var ctx = new DesignWorkflowContext(
            Turn: new PreparedDesignTurn(Guid.NewGuid(), "canvas-1", "快速设计", "gpt-4o", [new TurnMessage("user", "画一个登录页")]),
            BaseMessages: [new ChatMessage(ChatRole.User, "画一个登录页")],
            CanvasTools: [],
            State: state,
            AgentRunner: runner,
            EventPublisher: publisher,
            RegisterPlanWaiter: null);

        await strategy.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Single(runner.Requests);
        Assert.Contains("Design-System-First", runner.Requests[0].Instructions ?? string.Empty);
    }

    [Fact]
    public async Task CanvasFileStorage_PersistsManifestAndFigBytesUnderOpenPencilCanvasesDir()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-design-storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new CanvasFileStorage(tempDir);
            Assert.Null(await storage.LoadManifestAsync());
            Assert.Null(await storage.ReadFigBase64Async("c1"));

            using var manifestDoc = System.Text.Json.JsonDocument.Parse("""{"activeCanvasId":"c1","canvases":[{"id":"c1","name":"Home","updatedAt":123}]}""");
            await storage.SaveManifestAsync(manifestDoc.RootElement);
            var loadedManifest = await storage.LoadManifestAsync();
            Assert.NotNull(loadedManifest);
            Assert.Equal("c1", loadedManifest.Value.GetProperty("activeCanvasId").GetString());

            var sampleBase64 = Convert.ToBase64String([1, 2, 3, 4, 5]);
            await storage.WriteFigBase64Async("../c1", sampleBase64);
            Assert.Equal(sampleBase64, await storage.ReadFigBase64Async("../c1"));
            Assert.True(File.Exists(Path.Combine(tempDir, "openpencil-canvases", "___c1.fig")));

            await storage.DeleteFigAsync("../c1");
            Assert.Null(await storage.ReadFigBase64Async("../c1"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class RecordingDesignAgentRunner(params string[] responses) : IDesignAgentRunner
    {
        private int _index;
        public List<DesignAgentRunRequest> Requests { get; } = [];

        public async IAsyncEnumerable<DesignAgentRunUpdate> RunStreamingAsync(
            DesignAgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Requests.Add(request);
            await Task.Yield();
            var idx = Interlocked.Increment(ref _index) - 1;
            var text = idx < responses.Length ? responses[idx] : responses[^1];
            yield return new DesignAgentRunUpdate(text);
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
