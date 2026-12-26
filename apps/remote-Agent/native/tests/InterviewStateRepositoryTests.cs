using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Maf.Agent.Infrastructure.Workflows.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class InterviewStateRepositoryTests
{
    private static AgentTurnRunner CreateRunner(
        IAiClientProvider provider,
        IAiSettings aiSettings,
        ISessionStore store,
        IClientToolBroker broker,
        IEnumerable<IAgentWorkflowStrategy>? workflows = null)
    {
        ITokenEstimator estimator = new HeuristicTokenEstimator();
        var defaultTrimmer = new SlidingGroupContextTrimmer(estimator);
        var interviewTrimmer = new InterviewContextTrimmer(defaultTrimmer, maxTrailingMessages: 4);
        ILlmStructuredOutputParser parser = new LlmStructuredOutputParser();
        IStudyStateRepository studyRepo = new SessionStudyStateRepository(store);
        IInterviewStateRepository interviewRepo = new SessionInterviewStateRepository(store);
        ILearningStateTransitionService studyTransitions = new LearningStateTransitionService();
        var planValidator = new PlanProposalValidator();
        var validator = new CurriculumValidator();
        var interviewValidator = new InterviewValidator();
        IMafExecutorAdapter executorAdapter = new MafExecutorAdapter();
        var registered = workflows ??
        [
            new DirectAgentWorkflowStrategy(),
            new AgentPlanWorkflow(parser, planValidator, executorAdapter),
            new AgentStudyWorkflow(studyRepo, parser, studyTransitions, validator, executorAdapter),
            new AgentInterviewWorkflow(interviewRepo, interviewTrimmer, parser, interviewValidator, executorAdapter)
        ];
        var runtimeFactory = new MafTurnRuntimeFactory(
            provider,
            aiSettings,
            [],
            broker,
            defaultTrimmer,
            estimator,
            NullLogger<MafTurnRuntimeFactory>.Instance);
        return new AgentTurnRunner(
            store,
            runtimeFactory,
            defaultTrimmer,
            registered,
            writer => new ChannelChatEventPublisher(writer),
            NullLogger<AgentTurnRunner>.Instance);
    }

    [Theory]
    [InlineData("[INTERVIEW_ACTION:submit_code] 我已写完代码", "submit_code")]
    [InlineData("[INTERVIEW_ACTION:hint]", "hint")]
    [InlineData("  [interview_action:SKIP] 跳过  ", "skip")]
    [InlineData("[INTERVIEW_ACTION:finish] 提前交卷", "finish")]
    public void TryParseShortcut_RecognizesValidCommands(string prompt, string expectedKind)
    {
        var parsed = InterviewStateRepository.TryParseShortcut(prompt);
        Assert.NotNull(parsed);
        Assert.Equal(expectedKind, parsed.Value.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("普通回答内容")]
    [InlineData("[INTERVIEW_ACTION:unknown]")]
    [InlineData("[INTERVIEW_ACTION:submit_code")]
    public void TryParseShortcut_ReturnsNullForInvalidInputs(string? prompt)
    {
        Assert.Null(InterviewStateRepository.TryParseShortcut(prompt));
    }

    [Fact]
    public void StateMachine_AdvancesQuestionsAndCompletesOnLastQuestion()
    {
        var initial = new InterviewStateDto(
            Title: "前端综合面试",
            Phase: "interviewing",
            QuestionCount: 2,
            MixMode: "mixed",
            TopicFocus: "前端综合",
            Questions:
            [
                new InterviewQuestionDto("q1", 1, "coding", "手写并发限制调度器", "async", null, null, "in_progress"),
                new InterviewQuestionDto("q2", 2, "theory", "浏览器重排与重绘优化", "browser", null, null, "pending")
            ],
            CurrentIndex: 0,
            FollowUpUsed: false);

        var withFile = InterviewStateRepository.SetCurrentFilePath(initial, "interview/q01-scheduler.ts");
        Assert.Equal("interview/q01-scheduler.ts", withFile.Questions[0].FilePath);

        var withFollowUp = InterviewStateRepository.MarkFollowUpUsed(withFile);
        Assert.True(withFollowUp.FollowUpUsed);

        var afterFirst = InterviewStateRepository.CompleteCurrentAndAdvance(withFollowUp, "answered", 8, "队列调度清晰");
        Assert.Equal("interviewing", afterFirst.Phase);
        Assert.Equal(1, afterFirst.CurrentIndex);
        Assert.False(afterFirst.FollowUpUsed);
        Assert.Equal("answered", afterFirst.Questions[0].Status);
        Assert.Equal(8, afterFirst.Questions[0].Score);
        Assert.Equal("in_progress", afterFirst.Questions[1].Status);

        var afterSecond = InterviewStateRepository.CompleteCurrentAndAdvance(afterFirst, "skipped", null, "候选人跳过");
        Assert.Equal("completed", afterSecond.Phase);
        Assert.Equal("skipped", afterSecond.Questions[1].Status);
    }

    [Fact]
    public async Task SqlitePersistence_RoundTripsInterviewState()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-interview-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var session = AgentSession.Create("proj-interview", "前端面试", "gpt-4o");
            await store.InsertAsync(session);

            var repo = new SessionInterviewStateRepository(store);
            Assert.Null(await repo.LoadAsync(session.Id, CancellationToken.None));

            var state = new InterviewStateDto(
                Title: "React 与 TypeScript",
                Phase: "interviewing",
                QuestionCount: 3,
                MixMode: "coding",
                TopicFocus: "React 与 TypeScript",
                Questions:
                [
                    new InterviewQuestionDto("q1", 1, "coding", "手写 Promise.allSettled", "async", "notes/promise.md", "interview/q01-promise-all-settled.ts", "in_progress")
                ],
                CurrentIndex: 0,
                FollowUpUsed: false);

            await repo.SaveAsync(session.Id, state, CancellationToken.None);

            var loaded = await repo.LoadAsync(session.Id, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal("interviewing", loaded.Phase);
            Assert.Equal("React 与 TypeScript", loaded.Title);
            Assert.Single(loaded.Questions);
            Assert.Equal("interview/q01-promise-all-settled.ts", loaded.Questions[0].FilePath);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task InterviewWorkflow_BlocksOnSetupRequestPortAndEmitsStateUpdated()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-interview-e2e-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings();
            aiSettings.Update("https://gateway.example.com/v1", "sk-test", "gpt-4o", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-interview-e2e", "前端模拟面试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            var runner = CreateRunner(new FakeInterviewProvider(), aiSettings, store, broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "开始前端面试", 40, null);
            var waiters = new Dictionary<string, TaskCompletionSource<InterviewSetupDecisionDto>>();
            InterviewSetupProposalDto? receivedSetup = null;
            InterviewSetupDecisionDto? resolvedDecision = null;
            InterviewStateDto? updatedState = null;
            var reply = new StringBuilder();

            await foreach (var evt in runner.RunAsync(
                prepared,
                "wc:interview",
                10,
                mode: "interview",
                registerInterviewWaiter: reqId =>
                {
                    var tcs = new TaskCompletionSource<InterviewSetupDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
                    waiters[reqId] = tcs;
                    return tcs;
                }))
            {
                if (evt.Event == "interview_setup_requested" && evt.InterviewSetup is { } setup)
                {
                    receivedSetup = setup;
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(20);
                        waiters[setup.RequestId].TrySetResult(new InterviewSetupDecisionDto(
                            Approved: true,
                            QuestionCount: 2,
                            MixMode: "mixed",
                            CustomInput: "侧重异步与浏览器原理"));
                    });
                }
                else if (evt.Event == "interview_setup_resolved")
                {
                    resolvedDecision = evt.InterviewSetupDecision;
                }
                else if (evt.Event == "interview_state_updated")
                {
                    updatedState = evt.InterviewState;
                }
                else if (evt.Event == "message_delta")
                {
                    reply.Append(evt.Content);
                }
            }

            Assert.NotNull(receivedSetup);
            Assert.NotNull(resolvedDecision);
            Assert.True(resolvedDecision!.Approved);
            Assert.Equal(2, resolvedDecision.QuestionCount);
            Assert.NotNull(updatedState);
            Assert.Equal("interviewing", updatedState!.Phase);
            Assert.Equal(2, updatedState.Questions.Count);
            Assert.NotEmpty(reply.ToString());

            var persisted = await new SessionInterviewStateRepository(store).LoadAsync(created.Id, CancellationToken.None);
            Assert.NotNull(persisted);
            Assert.Equal("interviewing", persisted!.Phase);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ContextSlicer_IsolatesCurrentQuestionAndPreviousRounds()
    {
        var messages = new List<TurnMessage>
        {
            new("user", "上一轮面试开场"),
            new("assistant", "上一轮最终评估报告：得分 6/10"),
            new("assistant", "第 1 题：手写防抖"),
            new("user", "第 1 题我的代码"),
            new("assistant", "第 2 题：请解释浏览器重排重绘"),
            new("user", "我的初步回答"),
            new("assistant", "追问：transform 会触发重排吗？"),
            new("user", "不会，它在合成层处理")
        };

        var normalSlice = InterviewStateRepository.SliceCurrentQuestionContext(messages, followUpUsed: false);
        Assert.Equal(2, normalSlice.Count);
        Assert.Equal("追问：transform 会触发重排吗？", normalSlice[0].Text);
        Assert.Equal("不会，它在合成层处理", normalSlice[1].Text);

        var followUpSlice = InterviewStateRepository.SliceCurrentQuestionContext(messages, followUpUsed: true);
        Assert.Equal(4, followUpSlice.Count);
        Assert.Equal("第 2 题：请解释浏览器重排重绘", followUpSlice[0].Text);
        Assert.DoesNotContain(followUpSlice, m => (m.Text ?? string.Empty).Contains("上一轮最终评估报告"));
    }

    [Fact]
    public void InterviewContextTrimmer_OverloadsDefaultTrimmingWithTrailingCap()
    {
        ITokenEstimator estimator = new HeuristicTokenEstimator();
        var inner = new SlidingGroupContextTrimmer(estimator);
        IChatMessageContextTrimmer interviewTrimmer = new InterviewContextTrimmer(inner, maxTrailingMessages: 2);

        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Round 1 start"),
            new(ChatRole.Assistant, "Round 1 report"),
            new(ChatRole.Assistant, "Q1 prompt"),
            new(ChatRole.User, "Q1 answer")
        };

        var trimmed = interviewTrimmer.Trim(messages, budgetTokens: null);
        Assert.Equal(2, trimmed.Messages.Count);
        Assert.Equal(2, trimmed.DroppedMessages);
        Assert.Equal("Q1 prompt", trimmed.Messages[0].Text);
        Assert.Equal("Q1 answer", trimmed.Messages[1].Text);
    }

    [Fact]
    public void StripLeakedToolMarkupChunk_PreservesMarkdownSpacesAndNewlines()
    {
        string[] chunks = ["## ", "第 3/5 题", "\n\n", "### ", "业务场景", "\n", "```ts", "\n", "function ", "foo() {}", "\n", "```"];
        var joined = string.Concat(chunks.Select(AgentMessageFactory.StripLeakedToolMarkupChunk));
        Assert.Equal("## 第 3/5 题\n\n### 业务场景\n```ts\nfunction foo() {}\n```", joined);
    }

    [Fact]
    public async Task InterviewWorkflow_SecondRoundIsolatesContextAndDeduplicatesQuestions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-interview-r2-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings();
            aiSettings.Update("https://gateway.example.com/v1", "sk-test", "gpt-4o", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-interview-r2", "多轮模拟面试", null);

            // 模拟第一轮已经结束并留下旧对话记录与已考题目
            var round1Completed = new InterviewStateDto(
                Title: "第一轮前端面试",
                Phase: "completed",
                QuestionCount: 2,
                MixMode: "mixed",
                TopicFocus: "异步",
                Questions:
                [
                    new InterviewQuestionDto("q1", 1, "theory", "事件循环机制", "异步", null, null, "answered", 8, "好"),
                    new InterviewQuestionDto("q2", 2, "coding", "手写防抖", "工具函数", null, "interview/q02-debounce.ts", "answered", 7, "好")
                ],
                CurrentIndex: 1,
                FollowUpUsed: false);
            await new SessionInterviewStateRepository(store).SaveAsync(created.Id, round1Completed, CancellationToken.None);

            var provider = new SecondRoundInspectProvider();
            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            var runner = CreateRunner(provider, aiSettings, store, broker);

            var preparedBase = await sessions.PrepareTurnAsync(created.Id, "再来一轮全新的前端面试", 40, null);
            var prepared = preparedBase with
            {
                Messages =
                [
                    new TurnMessage("user", "开始第一轮面试"),
                    new TurnMessage("assistant", "OLD_ROUND_REPORT_LEAK_MARKER 第一轮最终评估报告"),
                    new TurnMessage("user", "再来一轮全新的前端面试")
                ]
            };
            var waiters = new Dictionary<string, TaskCompletionSource<InterviewSetupDecisionDto>>();
            InterviewStateDto? updatedState = null;

            await foreach (var evt in runner.RunAsync(
                prepared,
                "wc:interview-r2",
                10,
                mode: "interview",
                registerInterviewWaiter: reqId =>
                {
                    var tcs = new TaskCompletionSource<InterviewSetupDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
                    waiters[reqId] = tcs;
                    return tcs;
                }))
            {
                if (evt.Event == "interview_setup_requested" && evt.InterviewSetup is { } setup)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(20);
                        waiters[setup.RequestId].TrySetResult(new InterviewSetupDecisionDto(
                            Approved: true,
                            QuestionCount: 2,
                            MixMode: "mixed"));
                    });
                }
                else if (evt.Event == "interview_state_updated")
                {
                    updatedState = evt.InterviewState;
                }
            }

            // 1. 任何子阶段（Planner / Generator / Presenter）均不得看到上一轮报告上下文
            Assert.NotEmpty(provider.CapturedPrompts);
            Assert.All(provider.CapturedPrompts, text => Assert.DoesNotContain("OLD_ROUND_REPORT_LEAK_MARKER", text));

            // 2. Planner 和 Generator 均收到历史已考去重清单
            Assert.Contains("事件循环机制", provider.CapturedPrompts[0]);
            Assert.Contains("手写防抖", provider.CapturedPrompts[0]);

            // 3. 即使模型试图复出「事件循环机制」，解析层也会强制去重，最终题单全部为新题
            Assert.NotNull(updatedState);
            Assert.Equal(2, updatedState!.Questions.Count);
            Assert.DoesNotContain(updatedState.Questions, q => q.Title == "事件循环机制");
            Assert.DoesNotContain(updatedState.Questions, q => q.Title == "手写防抖");
            Assert.NotNull(updatedState.PreviousAskedTitles);
            Assert.Contains("事件循环机制", updatedState.PreviousAskedTitles!);
            Assert.Contains("手写防抖", updatedState.PreviousAskedTitles!);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class SecondRoundInspectProvider : IAiClientProvider, IChatClient
    {
        private int _callIndex;
        public List<string> CapturedPrompts { get; } = [];

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("openai", true, null, null);
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, NextPayload(messages))));

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, NextPayload(messages));
        }

        private string NextPayload(IEnumerable<ChatMessage> messages)
        {
            CapturedPrompts.Add(string.Join("\n---\n", messages.Select(m => m.Text ?? string.Empty)));
            var idx = Interlocked.Increment(ref _callIndex);
            return idx switch
            {
                1 => """{"title":"第二轮前端模拟面试","summary":"已避开上一轮考点","recommendedCount":2,"recommendedMixMode":"mixed","suggestedTopics":["HTTP缓存","LRU缓存"],"question":"请确认配置"}""",
                // 故意混入一道旧题「事件循环机制」+ 两道新题，验证解析层自动去重
                2 => """{"title":"第二轮前端模拟面试","questions":[{"id":"q0","index":1,"type":"theory","title":"事件循环机制","topic":"异步","sourceRef":null,"filePath":null},{"id":"q1","index":2,"type":"theory","title":"HTTP 强缓存与协商缓存机制","topic":"网络","sourceRef":null,"filePath":null},{"id":"q2","index":3,"type":"coding","title":"手写 LRU 缓存","topic":"数据结构","sourceRef":null,"filePath":"interview/q02-lru.ts"}]}""",
                _ => "第 1 题：请详细说明 HTTP 强缓存与协商缓存的协作流程。"
            };
        }
    }

    private sealed class FakeInterviewProvider : IAiClientProvider, IChatClient
    {
        private int _callIndex;
        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("openai", true, null, null);
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, NextPayload())));

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, NextPayload());
        }

        private string NextPayload()
        {
            var idx = Interlocked.Increment(ref _callIndex);
            return idx switch
            {
                1 => """{"title":"前端核心模拟面试","summary":"测试摘要","recommendedCount":5,"recommendedMixMode":"mixed","suggestedTopics":["异步","浏览器"],"question":"请确认配置"}""",
                2 => """{"title":"前端核心模拟面试","questions":[{"id":"q1","index":1,"type":"theory","title":"事件循环机制","topic":"异步","sourceRef":null,"filePath":null},{"id":"q2","index":2,"type":"coding","title":"手写防抖","topic":"工具函数","sourceRef":null,"filePath":"interview/q02-debounce.ts"}]}""",
                _ => "第 1 题：请阐述浏览器的事件循环与微任务执行时机。"
            };
        }
    }
}
