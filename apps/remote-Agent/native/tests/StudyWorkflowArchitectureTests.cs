using System.Runtime.CompilerServices;
using Maf.Agent.Application;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Services;
using Maf.Agent.Infrastructure;
using Maf.Agent.Infrastructure.Workflows.Maf;
using Microsoft.Extensions.AI;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class StudyWorkflowArchitectureTests
{
    [Fact]
    public void Parser_ParsesCurriculumWithSurroundingNoiseAndDsml()
    {
        var parser = new LlmStructuredOutputParser();
        const string raw = """
            ```json
            {
              "learningObjective": "掌握状态机与中间件管道",
              "summary": "从入口到执行逐层拆解",
              "units": [
                { "id": "u1", "concept": "入口调度", "objective": "理解分发机制", "prerequisites": [], "presentationType": "mermaid_flow" },
                { "id": "u2", "concept": "管道中间件", "objective": "理解装饰器链", "prerequisites": ["u1"], "presentationType": "mermaid_sequence" }
              ],
              "graph": {
                "nodes": [
                  { "id": "u1", "label": "入口调度", "summary": "路由模式", "unitId": "u1" },
                  { "id": "u2", "label": "管道中间件", "summary": "上下文裁切", "unitId": "u2" }
                ],
                "edges": [
                  { "from": "u1", "to": "u2", "label": "装配" }
                ]
              },
              "question": "确认路线？"
            }
            ```
            <｜DSML｜function_calls><｜DSML｜invoke name="read_file"></｜DSML｜invoke></｜DSML｜function_calls>
            """;

        var result = parser.ParseCurriculum(raw);
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("掌握状态机与中间件管道", result.Value!.LearningObjective);
        Assert.Equal(2, result.Value.Units.Count);
        Assert.Single(result.Value.GraphEdges);
    }

    [Fact]
    public void Parser_ReturnsFailureResultOnMalformedJson()
    {
        var parser = new LlmStructuredOutputParser();
        var badCurriculum = parser.ParseCurriculum("{ invalid json");
        Assert.False(badCurriculum.IsSuccess);
        Assert.NotNull(badCurriculum.Error);

        var badEval = parser.ParseEvaluation("not json at all");
        Assert.False(badEval.IsSuccess);
        Assert.NotNull(badEval.Error);
    }

    [Fact]
    public async Task BuildCurriculumExecutor_WritesProposalToContextAndFallsBackToSynthesizer()
    {
        var runner = new StubAgentRunner(
            "not valid json at all",
            """{"learningObjective":"深入 MAF","summary":"两步走","units":[{"id":"u1","concept":"WorkflowBuilder","objective":"掌握图编排","prerequisites":[],"presentationType":"mermaid_flow"}],"graph":{"nodes":[],"edges":[]},"question":"是否确认？"}""");
        var ctx = new InMemoryWorkflowExecutionContext();

        var executor = new BuildCurriculumExecutor(runner, new LlmStructuredOutputParser(), new CurriculumValidator());
        var output = await executor.ExecuteAsync(
            new BuildCurriculumInput([new ChatMessage(ChatRole.User, "学 MAF")], [], 6),
            ctx,
            CancellationToken.None);

        Assert.Equal(2, runner.CallCount);
        Assert.Equal("深入 MAF", output.Proposal.LearningObjective);
        var fromCtx = await ctx.GetStateAsync<StudyPlanProposalDto>(WorkflowStateKeys.StudyProposal, CancellationToken.None);
        Assert.NotNull(fromCtx);
        Assert.Equal("深入 MAF", fromCtx!.LearningObjective);
    }

    [Fact]
    public async Task ApplyStudyDecisionExecutor_ReadsProposalFromContext()
    {
        var transitions = new LearningStateTransitionService();
        var validator = new CurriculumValidator();
        var executor = new ApplyStudyDecisionExecutor(transitions, validator);
        var ctx = new InMemoryWorkflowExecutionContext();
        await ctx.SetStateAsync(WorkflowStateKeys.StudyProposal, SampleProposal(), CancellationToken.None);

        var cancelled = await executor.ExecuteAsync(
            new ApplyStudyDecisionInput(new StudyPlanDecisionDto(false, CustomInput: "换个主题")),
            ctx,
            CancellationToken.None);
        Assert.False(cancelled.Approved);
        Assert.Null(cancelled.InitialState);
        Assert.Contains("换个主题", cancelled.CancelMessage);

        var approved = await executor.ExecuteAsync(
            new ApplyStudyDecisionInput(new StudyPlanDecisionDto(true, ["u1"], "u2", "结合源码")),
            ctx,
            CancellationToken.None);
        Assert.True(approved.Approved);
        Assert.NotNull(approved.InitialState);
        Assert.Equal("learning", approved.InitialState!.Phase);
        Assert.Equal(1, approved.InitialState.CurrentUnitIndex);
        Assert.Equal("skipped", approved.InitialState.Units[0].Mastery);
        Assert.Equal("in_progress", approved.InitialState.Units[1].Mastery);
        Assert.Equal("结合源码", approved.InitialState.UserPreference);
    }

    [Fact]
    public async Task EvaluateUnderstandingExecutor_ParsesStructuredEvaluation()
    {
        var runner = new StubAgentRunner(
            """{"intent":"answer","mastery":"mastered","strengths":"准确解释了状态隔离","gaps":"","nextAction":"advance","briefFeedback":"理解很到位"}""");
        var executor = new EvaluateUnderstandingExecutor(runner, new LlmStructuredOutputParser());
        var state = new LearningStateTransitionService().InitializeFromDecision(SampleProposal(), new StudyPlanDecisionDto(true));

        var output = await executor.ExecuteAsync(
            new EvaluateUnderstandingInput(state, state.Units[0], "因为每个执行器只依赖抽象接口"),
            new InMemoryWorkflowExecutionContext(),
            CancellationToken.None);

        Assert.Equal("answer", output.Evaluation.Intent);
        Assert.Equal("mastered", output.Evaluation.Mastery);
        Assert.Equal("advance", output.Evaluation.NextAction);
    }

    [Fact]
    public async Task PresentUnitExecutor_PublishesStreamEventsAndExtractsLastQuestion()
    {
        var runner = new StubAgentRunner("讲解正文第一段。\n\n**思考题**：如果两个中间件顺序颠倒会发生什么？");
        var publisher = new CapturingEventPublisher();
        var executor = new PresentUnitExecutor(runner, publisher);
        var state = new LearningStateTransitionService().InitializeFromDecision(SampleProposal(), new StudyPlanDecisionDto(true));

        var result = await executor.ExecuteAsync(
            new PresentUnitInput(state, [new ChatMessage(ChatRole.User, "开始")], [], 6, null, null),
            new InMemoryWorkflowExecutionContext(),
            CancellationToken.None);

        Assert.Single(publisher.Events);
        Assert.Equal("message_delta", publisher.Events[0].Event);
        Assert.Contains("如果两个中间件顺序颠倒会发生什么？", result.ExtractedQuestion);
    }

    [Fact]
    public async Task SynthesizeExecutor_PublishesSynthesisOutputViaPublisher()
    {
        var runner = new StubAgentRunner("# 全局总结\n```mermaid\nflowchart LR\nA-->B\n```");
        var publisher = new CapturingEventPublisher();
        var executor = new SynthesizeExecutor(runner, publisher);
        var state = new LearningStateTransitionService().InitializeFromDecision(SampleProposal(), new StudyPlanDecisionDto(true))
            with { Phase = "completed" };

        var output = await executor.ExecuteAsync(
            new SynthesizeInput(state, [new ChatMessage(ChatRole.User, "总结")], [], 6, null, null),
            new InMemoryWorkflowExecutionContext(),
            CancellationToken.None);

        Assert.Equal(output.SynthesisText, string.Concat(publisher.Events.Select(e => e.Content)));
        Assert.Contains("全局总结", output.SynthesisText);
    }

    [Fact]
    public void LearningStateTransitionService_HandlesShortcutsAndEvaluations()
    {
        var service = new LearningStateTransitionService();
        var state = service.InitializeFromDecision(SampleProposal(), new StudyPlanDecisionDto(true));

        var hint = service.ApplyShortcut(state, new StudyShortcut("hint"));
        Assert.Equal(LearningTransitionOutcome.PresentUnit, hint.Outcome);
        Assert.Equal("give_hint", hint.NextState.CurrentAction);

        var advance1 = service.ApplyShortcut(state, new StudyShortcut("advance"));
        Assert.Equal(LearningTransitionOutcome.PresentUnit, advance1.Outcome);
        Assert.Equal(1, advance1.NextState.CurrentUnitIndex);

        var advance2 = service.ApplyShortcut(advance1.NextState, new StudyShortcut("advance"));
        Assert.Equal(LearningTransitionOutcome.Synthesize, advance2.Outcome);
        Assert.Equal("completed", advance2.NextState.Phase);

        var partial = service.ApplyEvaluation(
            state,
            new StudyEvaluationResult("answer", "partial", "答对主线", "漏了并发边界", "give_hint", "再想想并发"),
            "我的回答");
        Assert.Equal(LearningTransitionOutcome.PresentUnit, partial.Outcome);
        Assert.Contains("漏了并发边界", partial.NextState.Units[0].WeakPoints);

        var newTopic = service.ApplyEvaluation(
            state,
            new StudyEvaluationResult("new_topic", "partial", "", "", "clarify", ""),
            "我想换个主题学");
        Assert.Equal(LearningTransitionOutcome.RebuildCurriculum, newTopic.Outcome);
    }

    private static StudyPlanProposalDto SampleProposal()
    {
        var units = new List<StudyUnitDto>
        {
            new("u1", "单元一", "目标一", [], "mermaid_flow", "not_started"),
            new("u2", "单元二", "目标二", ["u1"], "mermaid_sequence", "not_started")
        };
        var graph = new StudyKnowledgeGraphDto(
            [new("u1", "单元一", "目标一", "u1"), new("u2", "单元二", "目标二", "u2")],
            [new("u1", "u2", "进阶")]);
        return new StudyPlanProposalDto("req-1", "测试目标", "测试摘要", units, graph, "请确认");
    }

    private sealed class CapturingEventPublisher : IChatEventPublisher
    {
        public List<ChatStreamEvent> Events { get; } = [];
        public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        {
            Events.Add(chatEvent);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class StubAgentRunner(params string[] responses) : IAgentRunner
    {
        private int _index;
        public int CallCount => _index;

        public async IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            var idx = Interlocked.Increment(ref _index) - 1;
            var text = idx < responses.Length ? responses[idx] : responses[^1];
            yield return new AgentRunUpdate(text);
        }
    }
}
