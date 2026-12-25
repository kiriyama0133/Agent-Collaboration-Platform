using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Maf.Agent.Application;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Executors.Plan.Contracts;
using Maf.Agent.Application.Services;
using Maf.Agent.Infrastructure;
using Maf.Agent.Infrastructure.Workflows.Maf;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class PlanAndInterviewExecutorTests
{
    [Fact]
    public async Task BuildPlanExecutor_AndExecutePlanExecutor_ShareProposalViaContext()
    {
        var runner = new StubAgentRunner(
            """{"title":"重构表单","summary":"拆分校验与提交","steps":[{"id":"1","title":"抽离校验","description":"新增 validator"}],"question":"确认？","options":[{"id":"opt_1","label":"推荐方案","description":"全量执行","recommended":true}]}""",
            "已完成表单校验抽离。");
        var validator = new PlanProposalValidator();
        var publisher = new CapturingEventPublisher();
        var ctx = new InMemoryWorkflowExecutionContext();

        var buildExecutor = new BuildPlanExecutor(runner, new LlmStructuredOutputParser(), validator);
        var planOutput = await buildExecutor.ExecuteAsync(
            new BuildPlanInput([new ChatMessage(ChatRole.User, "重构表单")], [], 5),
            ctx,
            CancellationToken.None);

        Assert.Equal("重构表单", planOutput.Proposal.Title);
        Assert.Single(planOutput.Proposal.Steps);

        // 不传 ExplicitPlan，验证 ExecutePlanExecutor 从共享 Workflow Context 读取提案
        var executeExecutor = new ExecutePlanExecutor(runner, validator, publisher);
        var execOutput = await executeExecutor.ExecuteAsync(
            new ExecutePlanInput(
                new PlanDecisionDto(true, "opt_1", "推荐方案", "保留旧接口"),
                [new ChatMessage(ChatRole.User, "重构表单")],
                [],
                5,
                null),
            ctx,
            CancellationToken.None);

        Assert.True(execOutput.Approved);
        Assert.Equal("已完成表单校验抽离。", execOutput.OutputText);
        Assert.Equal("已完成表单校验抽离。", string.Concat(publisher.Events.Select(e => e.Content)));
    }

    [Fact]
    public async Task GenerateInterviewQuestionsExecutor_DeduplicatesAndRejectsEmptyOutput()
    {
        var runner = new StubAgentRunner(
            """{"title":"面试","questions":[{"id":"q1","index":1,"type":"theory","title":"事件循环","topic":"异步","sourceRef":null,"filePath":null},{"id":"q2","index":2,"type":"coding","title":"手写 LRU 缓存","topic":"数据结构","sourceRef":null,"filePath":"interview/q01-lru.ts"}]}""",
            """{"title":"面试","questions":[{"id":"q1","index":1,"type":"coding","title":"手写 LRU 缓存","topic":"数据结构","sourceRef":null,"filePath":"interview/q01-lru.ts"},{"id":"q2","index":2,"type":"theory","title":"HTTP 强缓存与协商缓存","topic":"网络","sourceRef":null,"filePath":null}]}""");

        var executor = new GenerateInterviewQuestionsExecutor(runner, new LlmStructuredOutputParser(), new InterviewValidator());
        var output = await executor.ExecuteAsync(
            new GenerateInterviewQuestionsInput("前端面试", 2, "mixed", ["网络"], null, ["事件循环"], [], 4),
            new InMemoryWorkflowExecutionContext(),
            CancellationToken.None);

        Assert.Equal(2, output.Questions.Count);
        Assert.DoesNotContain(output.Questions, q => q.Title == "事件循环");

        var failingRunner = new StubAgentRunner("invalid", "still invalid");
        var failingExecutor = new GenerateInterviewQuestionsExecutor(failingRunner, new LlmStructuredOutputParser(), new InterviewValidator());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingExecutor.ExecuteAsync(
                new GenerateInterviewQuestionsInput("前端面试", 2, "mixed", [], null, [], [], 4),
                new InMemoryWorkflowExecutionContext(),
                CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task PresentInterviewQuestionExecutor_PublishesMarkdownAndResolvesFilePath()
    {
        var runner = new StubAgentRunner("## ", "第 1/2 题", "\n\n请编辑 `interview/q01-debounce.ts` 完成实现。");
        var publisher = new CapturingEventPublisher();
        var executor = new PresentInterviewQuestionExecutor(runner, publisher);
        var state = new InterviewStateDto(
            Title: "测试面试",
            Phase: "interviewing",
            QuestionCount: 2,
            MixMode: "coding",
            TopicFocus: "工具函数",
            Questions: [new InterviewQuestionDto("q1", 1, "coding", "手写防抖", "工具函数", null, "interview/q01-debounce.ts", "in_progress")],
            CurrentIndex: 0);

        var result = await executor.ExecuteAsync(
            new PresentInterviewQuestionInput(state, [], 4, null),
            new InMemoryWorkflowExecutionContext(),
            CancellationToken.None);

        Assert.Equal("## 第 1/2 题\n\n请编辑 `interview/q01-debounce.ts` 完成实现。", result.FullText);
        Assert.Equal(result.FullText, string.Concat(publisher.Events.Select(e => e.Content)));
        Assert.Equal("interview/q01-debounce.ts", result.ResolvedFilePath);
    }

    [Fact]
    public async Task MafExecutorAdapter_SharesStateAcrossSuperstepsViaSharedScope()
    {
        var adapter = new MafExecutorAdapter();
        var writerExec = new WriteStateTestExecutor();
        var readerExec = new ReadStateTestExecutor();

        var nodeA = adapter.Bind(writerExec, "StateWriterNode");
        var nodeB = adapter.Bind(readerExec, "StateReaderNode");

        var workflow = new WorkflowBuilder(nodeA)
            .WithName("MafSharedScopeIntegrationTest")
            .AddEdge(nodeA, nodeB)
            .WithOutputFrom(nodeB)
            .Build();

        string? observedFromSuperstep2 = null;
        await using var run = await InProcessExecution.RunStreamingAsync(
            workflow,
            new EchoPayload("cross-superstep-token-42"),
            cancellationToken: CancellationToken.None);

        await foreach (var evt in run.WatchStreamAsync(CancellationToken.None))
        {
            if (evt is WorkflowOutputEvent outputEvt && outputEvt.Is<EchoPayload>(out var payload))
            {
                observedFromSuperstep2 = payload.Value;
            }
        }

        Assert.Equal("read:cross-superstep-token-42", observedFromSuperstep2);
    }

    [Fact]
    public async Task StatelessExecutor_HandlesConcurrentExecutionsWithoutStatePollution()
    {
        // 共享同一个无状态 PresentInterviewReportExecutor 实例并发执行 8 次
        var echoRunner = new EchoTitleAgentRunner();
        var publisher = new ThreadSafeEventPublisher();
        var sharedExecutor = new PresentInterviewReportExecutor(echoRunner, publisher);

        var tasks = Enumerable.Range(1, 8).Select(async i =>
        {
            var title = $"ConcurrentInterview-{i}";
            var completed = new InterviewStateDto(title, "completed", 1, "theory", null, [], 0);
            var output = await sharedExecutor.ExecuteAsync(
                new PresentInterviewReportInput(completed, null),
                new InMemoryWorkflowExecutionContext(),
                CancellationToken.None);
            return (Title: title, Report: output.Report);
        });

        var results = await Task.WhenAll(tasks);
        foreach (var (title, report) in results)
        {
            Assert.Contains(title, report);
            Assert.DoesNotContain(results.First(r => r.Title != title).Title, report);
        }
    }

    private sealed record EchoPayload(string Value) : IInputType, IOutputType;

    private sealed class WriteStateTestExecutor : IWorkflowExecutor<EchoPayload, EchoPayload>
    {
        public async ValueTask<EchoPayload> ExecuteAsync(EchoPayload input, IWorkflowExecutionContext context, CancellationToken cancellationToken)
        {
            await context.SetStateAsync(WorkflowStateKeys.ExecutionMetadata, input.Value, cancellationToken);
            return input;
        }
    }

    private sealed class ReadStateTestExecutor : IWorkflowExecutor<EchoPayload, EchoPayload>
    {
        public async ValueTask<EchoPayload> ExecuteAsync(EchoPayload input, IWorkflowExecutionContext context, CancellationToken cancellationToken)
        {
            var stored = await context.GetStateAsync<string>(WorkflowStateKeys.ExecutionMetadata, cancellationToken);
            return new EchoPayload($"read:{stored}");
        }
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

    private sealed class ThreadSafeEventPublisher : IChatEventPublisher
    {
        public ConcurrentBag<ChatStreamEvent> Events { get; } = [];
        public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        {
            Events.Add(chatEvent);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class EchoTitleAgentRunner : IAgentRunner
    {
        public async IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Random.Shared.Next(5, 25), cancellationToken);
            var prompt = request.Messages.FirstOrDefault()?.Text ?? string.Empty;
            yield return new AgentRunUpdate($"Report::{prompt}");
        }
    }

    private sealed class StubAgentRunner(params string[] responses) : IAgentRunner
    {
        private int _index;

        public async IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            if (responses.Length > 1 && request.AgentName == "MafInterviewPresenter")
            {
                foreach (var chunk in responses)
                {
                    yield return new AgentRunUpdate(chunk);
                }
                yield break;
            }

            var idx = Interlocked.Increment(ref _index) - 1;
            var text = idx < responses.Length ? responses[idx] : responses[^1];
            yield return new AgentRunUpdate(text);
        }
    }
}
