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

public sealed class AgentRuntimeTests
{
    private static AgentTurnRunner CreateRunner(
        IAiClientProvider provider,
        IAiSettings aiSettings,
        ISessionStore store,
        IEnumerable<IAgentTool> serverTools,
        IClientToolBroker broker,
        IMcpToolProvider? mcp = null,
        IEnumerable<IAgentWorkflowStrategy>? workflows = null)
    {
        ITokenEstimator estimator = new HeuristicTokenEstimator();
        var trimmer = new SlidingGroupContextTrimmer(estimator);
        var interviewTrimmer = new InterviewContextTrimmer(trimmer, maxTrailingMessages: 4);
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
            serverTools,
            broker,
            trimmer,
            estimator,
            NullLogger<MafTurnRuntimeFactory>.Instance,
            mcp);
        return new AgentTurnRunner(
            store,
            runtimeFactory,
            trimmer,
            registered,
            writer => new ChannelChatEventPublisher(writer),
            NullLogger<AgentTurnRunner>.Instance);
    }

    [Fact]
    public void ClientToolBroker_IsolatesByProjectIdAndValidatesSchema()
    {
        var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
        broker.Register("wc:1", "proj-a",
        [
            Decl("read_file"),
            Decl("9invalid"),
            Decl("bad_schema", schema: """{"type":"string"}""")
        ]);

        Assert.Empty(broker.Resolve("wc:1", "proj-b"));
        Assert.Empty(broker.Resolve("wc:1", null));
        var tools = broker.Resolve("wc:1", "proj-a");
        Assert.Single(tools);
        Assert.Equal("read_file", tools[0].Definition.Name);
    }

    [Fact]
    public async Task ClientToolBroker_UnregisterFailsPendingCalls()
    {
        var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
        broker.Register("wc:1", "proj-a", [Decl("run_command")]);

        var pending = broker.RequestAsync("wc:1", "call-1", "run_command", null, CancellationToken.None);
        broker.Unregister("wc:1");

        var result = await pending;
        Assert.True(result.Failed);
        Assert.False(broker.TryComplete("wc:1", "call-1", "ok", false));
    }

    [Fact]
    public void ChatAttachment_RejectsInvalidOrOversizedPayloads()
    {
        Assert.Throws<InputValidationException>(() =>
            ChatAttachment.ValidateList([null]));

        Assert.Throws<InputValidationException>(() =>
            ChatAttachment.Create("x.svg", "image/svg+xml", new byte[] { 1, 2, 3 }, 3));

        Assert.Throws<InputValidationException>(() =>
            ChatAttachment.Create("x.png", "image/png", new byte[] { 1, 2, 3 }, -5));

        Assert.Throws<InputValidationException>(() =>
            DataUrlAttachmentCodec.Decode("x.png", "image/png", "not-a-valid-data-url", 10));
    }

    [Fact]
    public void AgentContextWindow_PreservesCurrentTurnWhenToolScreenshotAppended()
    {
        var oldTurn = new ChatMessage(ChatRole.User, new string('x', 4000));
        var currentQuestion = new ChatMessage(ChatRole.User, "检查页面布局并截图");
        var toolCall = new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", "capture_screenshot")]);
        var toolRes = new ChatMessage(ChatRole.Tool, [new FunctionResultContent("c1", "ok")]);
        var screenshot = new ChatMessage(ChatRole.User, "capture_screenshot 返回的图片：")
        {
            AdditionalProperties = new AdditionalPropertiesDictionary { [ContextMetadataKeys.SyntheticImageFlag] = true }
        };

        var trimmer = new SlidingGroupContextTrimmer(new HeuristicTokenEstimator());
        var trimmed = trimmer.Trim([oldTurn, currentQuestion, toolCall, toolRes, screenshot], budgetTokens: 600);

        Assert.Equal(4, trimmed.Messages.Count);
        Assert.Same(currentQuestion, trimmed.Messages[0]);
        Assert.Same(screenshot, trimmed.Messages[3]);
    }

    [Fact]
    public async Task AgentSession_RequiresProjectIdAndIsolatesList()
    {
        Assert.Throws<InputValidationException>(() => AgentSession.Create("  ", "title", "gpt-4o"));

        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            await store.InsertAsync(AgentSession.Create("proj-1", "P1 Session", "gpt-4o"));
            await store.InsertAsync(AgentSession.Create("proj-2", "P2 Session", "gpt-4o"));

            var p1List = await store.ListAsync("proj-1");
            Assert.Single(p1List);
            Assert.Equal("P1 Session", p1List[0].Title);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static ClientToolDeclaration Decl(string name, string schema = """{"type":"object","properties":{}}""")
        => new(name, $"desc {name}", JsonDocument.Parse(schema).RootElement.Clone());

    private const string SamplePngDataUrl =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

    [Fact]
    public async Task AgentTurnRunner_UsesActiveConfiguredModel_AndDeliversScreenshotBytesWithoutDegrading()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-vision-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-real", "deepseek-flash", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-web", "测试会话", null);
            Assert.Equal("deepseek-flash", created.ModelId);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:test", "proj-web", [Decl("capture_app_view")]);

            var fakeProvider = new ScreenshotInspectClientProvider(broker);
            var runner = CreateRunner(
                fakeProvider,
                aiSettings,
                store,
                [],
                broker);

            var userImg = DataUrlAttachmentCodec.Decode("upload.png", "image/png", SamplePngDataUrl, 68);
            var prepared = await sessions.PrepareTurnAsync(created.Id, "看看附图并截图核对", 40, [userImg]);

            var toolResults = new List<string>();
            var reply = new StringBuilder();
            await foreach (var evt in runner.RunAsync(prepared, "wc:test", 5))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    _ = Task.Run(async () =>
                    {
                        var shot = DataUrlAttachmentCodec.Decode("shot.png", "image/png", SamplePngDataUrl, 68);
                        while (!broker.TryComplete("wc:test", callId, "Captured 1280x892px of the app view", false, [shot]))
                        {
                            await Task.Delay(10);
                        }
                    });
                }
                else if (evt.Event == "tool_result" && evt.Result is not null)
                {
                    toolResults.Add(evt.Result);
                }
                else if (evt.Event == "message_delta")
                {
                    reply.Append(evt.Content);
                }
            }

            Assert.Single(toolResults);
            Assert.DoesNotContain("当前模型不支持多模态图片输入", toolResults[0]);
            Assert.True(fakeProvider.SawUserImageBytes);
            Assert.True(fakeProvider.SawToolScreenshotBytes);
            Assert.Equal("已同时收到用户附图与实时截图字节", reply.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class ScreenshotInspectClientProvider(ClientToolBroker broker) : IAiClientProvider, IChatClient
    {
        private readonly AiClientProvider _realAdapter = new();
        private int _round;
        public bool SawUserImageBytes { get; private set; }
        public bool SawToolScreenshotBytes { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;

        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId)
            => _realAdapter.ResolveAdapter(endpoint, modelId);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var list = messages.ToList();
            if (_round == 0)
            {
                SawUserImageBytes = list.Any(m => m.Role == ChatRole.User && m.Contents.Any(c => c is DataContent));
                _round++;
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent("call-shot-1", "capture_app_view")]);
                yield break;
            }

            SawToolScreenshotBytes = list.Any(m =>
                m.AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true
                && m.Contents.Any(c => c is DataContent));
            _ = broker;
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "已同时收到用户附图与实时截图字节");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task PlanModeWorkflow_IsolatesReadOnlyToolsInPlanner_SuspendsAtRequestPort_AndAppliesCustomHitlInput()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-plan-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings();
            aiSettings.Update("https://gateway.example.com/v1", "sk-plan", "claude-sonnet-4-5", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-plan", "Plan 模式会话", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:plan", "proj-plan", [Decl("read_file"), Decl("write_file")]);

            var planProvider = new PlanWorkflowInspectProvider();
            var runner = CreateRunner(
                planProvider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "帮我重构登录表单", 40, null);
            var pendingWaiters = new Dictionary<string, TaskCompletionSource<PlanDecisionDto>>();

            PlanProposalDto? receivedPlan = null;
            PlanDecisionDto? resolvedDecision = null;
            var finalReply = new StringBuilder();

            await foreach (var evt in runner.RunAsync(
                prepared,
                "wc:plan",
                10,
                mode: "plan",
                registerPlanWaiter: reqId =>
                {
                    var tcs = new TaskCompletionSource<PlanDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
                    pendingWaiters[reqId] = tcs;
                    return tcs;
                }))
            {
                if (evt.Event == "plan_approval_requested" && evt.Plan is { } plan)
                {
                    receivedPlan = plan;
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(20);
                        pendingWaiters[plan.RequestId].TrySetResult(new PlanDecisionDto(
                            Approved: true,
                            SelectedOptionId: "custom",
                            SelectedOptionLabel: "自定义方案",
                            CustomInput: "必须保留原有手机号登录分支并补充表单校验"));
                    });
                }
                else if (evt.Event == "plan_approval_resolved")
                {
                    resolvedDecision = evt.PlanDecision;
                }
                else if (evt.Event == "message_delta")
                {
                    finalReply.Append(evt.Content);
                }
            }

            // 1. Planner 阶段只挂载了 read_file，物理屏蔽了 write_file
            Assert.Contains("read_file", planProvider.PlannerToolNames);
            Assert.DoesNotContain("write_file", planProvider.PlannerToolNames);

            // 2. RequestPort 成功挂起并下发了结构化计划与选项
            Assert.NotNull(receivedPlan);
            Assert.Equal("登录表单重构计划", receivedPlan!.Title);
            Assert.Equal(2, receivedPlan.Steps.Count);
            Assert.NotNull(resolvedDecision);
            Assert.True(resolvedDecision!.Approved);

            // 3. Executor 阶段解锁了 write_file，并收到了用户的自定义附加要求
            Assert.Contains("write_file", planProvider.ExecutorToolNames);
            Assert.Contains("必须保留原有手机号登录分支并补充表单校验", planProvider.ExecutorPromptJoined);
            Assert.Equal("已按批准计划与自定义要求完成重构", finalReply.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class PlanWorkflowInspectProvider : IAiClientProvider, IChatClient
    {
        private int _callIndex;
        public List<string> PlannerToolNames { get; } = [];
        public List<string> ExecutorToolNames { get; } = [];
        public string ExecutorPromptJoined { get; private set; } = string.Empty;

        public IChatClient CreateClient(AiConfig config) => this;

        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId)
            => new("claude", true, null, null);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var toolNames = (options?.Tools ?? []).Select(t => t.Name).ToList();
            if (_callIndex == 0)
            {
                PlannerToolNames.AddRange(toolNames);
                _callIndex++;
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, """
                    {
                      "title": "登录表单重构计划",
                      "summary": "拆分表单状态与校验逻辑",
                      "steps": [
                        { "id": "1", "title": "抽离 useLoginForm", "description": "收敛表单校验" },
                        { "id": "2", "title": "更新 LoginView.vue", "description": "接入新组件" }
                      ],
                      "question": "请选择重构策略：",
                      "options": [
                        { "id": "full", "label": "完整拆分为 Composable", "description": "推荐做法", "recommended": true },
                        { "id": "inline", "label": "仅在原组件内整理", "description": "最小改动", "recommended": false }
                      ]
                    }
                    """);
                yield break;
            }

            ExecutorToolNames.AddRange(toolNames);
            ExecutorPromptJoined = string.Join("\n", messages.Select(m => m.Text));
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "已按批准计划与自定义要求完成重构");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task AgentTurnRunner_ExecutesMultipleClientToolsConcurrently_AndAcceptsOutOfOrderParallelCompletions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-parallel-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-parallel", "deepseek-flash", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-parallel", "并行工具测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:parallel", "proj-parallel", [Decl("read_file_a"), Decl("read_file_b")]);

            var parallelProvider = new ParallelToolsInspectProvider();
            var runner = CreateRunner(
                parallelProvider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "并行读取两个文件", 40, null);

            var bothEmitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var receivedCallIds = new List<string>();
            var reply = new StringBuilder();

            await foreach (var evt in runner.RunAsync(prepared, "wc:parallel", 5))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    receivedCallIds.Add(callId);
                    // 关键断言：只有当第 2 个 tool_call 也到达前端（未等第 1 个完成）时，才触发乱序并行回传
                    if (receivedCallIds.Count == 2)
                    {
                        bothEmitted.TrySetResult();
                        var firstId = receivedCallIds[0];
                        var secondId = receivedCallIds[1];
                        _ = Task.Run(async () =>
                        {
                            await bothEmitted.Task;
                            // 故意先回传第 2 个工具，再回传第 1 个工具（验证乱序并行回传）
                            while (!broker.TryComplete("wc:parallel", secondId, "content-of-B", false))
                            {
                                await Task.Delay(5);
                            }
                            while (!broker.TryComplete("wc:parallel", firstId, "content-of-A", false))
                            {
                                await Task.Delay(5);
                            }
                        });
                    }
                }
                else if (evt.Event == "message_delta")
                {
                    reply.Append(evt.Content);
                }
            }

            Assert.Equal(2, receivedCallIds.Count);
            Assert.Contains("content-of-A", parallelProvider.JoinedToolResults);
            Assert.Contains("content-of-B", parallelProvider.JoinedToolResults);
            Assert.Equal("并行读取完成", reply.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class ParallelToolsInspectProvider : IAiClientProvider, IChatClient
    {
        private int _round;
        public string JoinedToolResults { get; private set; } = string.Empty;

        public IChatClient CreateClient(AiConfig config) => this;

        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId)
            => new("deepseek", false, null, null);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (_round == 0)
            {
                _round++;
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("call-p1", "read_file_a"),
                    new FunctionCallContent("call-p2", "read_file_b")
                ]);
                yield break;
            }

            JoinedToolResults = string.Join(
                "|",
                messages
                    .SelectMany(m => m.Contents)
                    .OfType<FunctionResultContent>()
                    .Select(r => $"{r.CallId}:{r.Result}"));
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "并行读取完成");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task McpToolManager_SeedsDefaultWebMcpOutOfTheBox_PersistsChanges_AndDeliversWebMcpScreenshotsAndGuidance()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-mcp-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            // 1. 首次初始化默认预置并启用官方 WebMCP DevTools (chrome-devtools-mcp + WebMCP flags)
            await using (var manager1 = new McpToolManager(store, NullLogger<McpToolManager>.Instance))
            {
                var initial = Assert.Single(manager1.ListServers());
                Assert.Equal(McpToolManager.BuiltinWebMcpServerId, initial.Id);
                Assert.Equal("WebMCP DevTools", initial.Name);
                Assert.Equal("stdio", initial.Transport);
                Assert.Equal("npx", initial.Command);
                Assert.Contains("chrome-devtools-mcp@latest", initial.Args);
                Assert.Contains("--categoryExperimentalWebmcp", initial.Args);
                Assert.True(initial.Enabled);

                var saved = await manager1.UpsertAsync(new McpServerConfig(
                    Id: string.Empty,
                    Name: "Local Docs MCP",
                    Transport: "stdio",
                    Command: "npx",
                    Args: ["-y", "@modelcontextprotocol/server-memory"],
                    Enabled: false));

                Assert.Equal("disabled", saved.Status);
                Assert.Equal(2, manager1.ListServers().Count);
            }

            // 2. 重启后保留用户修改，若用户主动删除全部服务则不再强制回填
            await using (var manager2 = new McpToolManager(store, NullLogger<McpToolManager>.Instance))
            {
                var servers = manager2.ListServers();
                Assert.Equal(2, servers.Count);
                foreach (var server in servers)
                {
                    Assert.True(await manager2.RemoveAsync(server.Id));
                }
                Assert.Empty(manager2.ListServers());
            }

            await using (var manager3 = new McpToolManager(store, NullLogger<McpToolManager>.Instance))
            {
                Assert.Empty(manager3.ListServers());
            }

            // 3. Windows 下 npx.cmd 自动包装为 cmd.exe /d /c，非 Windows 保持原命令
            var winCmd = McpToolManager.ResolveStdioCommand("npx", ["-y", "@mcp-b/chrome-devtools-mcp@latest"], isWindows: true);
            Assert.Equal("cmd.exe", winCmd.Command);
            Assert.Equal(["/d", "/c", "npx", "-y", "@mcp-b/chrome-devtools-mcp@latest"], winCmd.Arguments);

            var posixCmd = McpToolManager.ResolveStdioCommand("npx", ["-y", "@mcp-b/chrome-devtools-mcp@latest"], isWindows: false);
            Assert.Equal("npx", posixCmd.Command);
            Assert.Equal(["-y", "@mcp-b/chrome-devtools-mcp@latest"], posixCmd.Arguments);

            // 4. WebMCP 工具注入系统提示词 + take_screenshot MCP 图像块多模态直传
            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-mcp", "deepseek-flash", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-mcp", "Native WebMCP 测试", null);
            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);

            var stubMcp = new StubMcpToolProvider();
            var inspectProvider = new NativeMcpCallProvider();
            var runner = CreateRunner(
                inspectProvider,
                aiSettings,
                store,
                [],
                broker,
                stubMcp);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "检查页面 WebMCP 工具并截图验证", 40, null);
            var events = new List<ChatStreamEvent>();
            await foreach (var evt in runner.RunAsync(prepared, "wc:mcp", 5))
            {
                events.Add(evt);
            }

            Assert.Contains("[MCP: StubMCP]", inspectProvider.ReceivedInstructions);
            Assert.Contains("Prefer structured server tools", inspectProvider.ReceivedInstructions);
            Assert.Contains(events, e => e.Event == "tool_call" && e.ToolName == "list_webmcp_tools");
            Assert.Contains(events, e => e.Event == "tool_result" && e.ToolName == "take_screenshot" && e.Result!.Contains("[image: image/png"));
            Assert.True(inspectProvider.SawMcpScreenshotBytes);
            Assert.Equal("WebMCP 调用与截图验证成功", string.Concat(events.Where(e => e.Event == "message_delta").Select(e => e.Content)));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class StubMcpToolProvider : IMcpToolProvider
    {
        private const string OnePxPngBase64 =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

        public IReadOnlyList<McpServerGuidance> GetActiveServerInstructions()
            => [new McpServerGuidance("StubMCP", "Prefer structured server tools declared via MCP handshake.")];

        public Task<IReadOnlyList<AIFunction>> ResolveToolsAsync(CancellationToken cancellationToken = default)
        {
            var listWebMcp = AIFunctionFactory.Create(
                () => "in-page tools: [app_get_state]",
                name: "list_webmcp_tools",
                description: "List navigator.modelContext WebMCP tools registered on the active page.");
            var takeScreenshot = AIFunctionFactory.Create(
                () => JsonDocument.Parse($$"""
                    {
                      "content": [
                        { "type": "text", "text": "Captured active page viewport" },
                        { "type": "image", "data": "{{OnePxPngBase64}}", "mimeType": "image/png" }
                      ],
                      "isError": false
                    }
                    """).RootElement.Clone(),
                name: "take_screenshot",
                description: "Capture screenshot of the current browser page via WebMCP DevTools.");
            return Task.FromResult<IReadOnlyList<AIFunction>>([listWebMcp, takeScreenshot]);
        }
    }

    private sealed class NativeMcpCallProvider : IAiClientProvider, IChatClient
    {
        private int _round;
        public string ReceivedInstructions { get; private set; } = string.Empty;
        public bool SawMcpScreenshotBytes { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;

        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId)
            => new("deepseek", false, null, null);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var list = messages.ToList();
            if (_round == 0)
            {
                ReceivedInstructions = options?.Instructions ?? string.Empty;
                _round++;
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("call-webmcp-1", "list_webmcp_tools"),
                    new FunctionCallContent("call-webmcp-2", "take_screenshot")
                ]);
                yield break;
            }

            SawMcpScreenshotBytes = list.Any(m =>
                m.AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true
                && m.Contents.Any(c => c is DataContent { MediaType: "image/png" }));
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "WebMCP 调用与截图验证成功");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task AgentTurnRunner_ConcurrentBatchOfThreeFailedTools_CountsAsSingleRoundAndRecovers()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-batch-fail-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-batch", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-batch", "并发失败不误熔断测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:batch", "proj-batch", [Decl("read_a"), Decl("read_b"), Decl("read_c")]);

            var provider = new ConcurrentBatchFailureRecoveryProvider();
            var runner = CreateRunner(
                provider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "并行试探三个文件", 40, null);
            var events = new List<ChatStreamEvent>();

            await foreach (var evt in runner.RunAsync(prepared, "wc:batch", 6))
            {
                events.Add(evt);
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    var isRecoveryCall = callId == "call-recover";
                    _ = Task.Run(async () =>
                    {
                        while (!broker.TryComplete(
                            "wc:batch",
                            callId,
                            isRecoveryCall ? "recovered-content" : "ENOENT: not found",
                            failed: !isRecoveryCall))
                        {
                            await Task.Delay(5);
                        }
                    });
                }
            }

            // 第一轮 3 个并发工具全部失败只计 1 轮失败，不触发 tool_stuck，允许第 2 轮成功恢复
            Assert.DoesNotContain(events, e => e.Event == "error" && e.Code == "tool_stuck");
            Assert.Equal(3, provider.ModelCalls);
            Assert.Equal("并发失败后已成功自纠恢复", string.Concat(events.Where(e => e.Event == "message_delta").Select(e => e.Content)));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task AgentTurnRunner_ContextBudgetExceeded_ShortCircuitsWithoutCallingUpstreamModel()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-budget-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-budget", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-budget", "预算熔断测试", null);
            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);

            var spyProvider = new CountingUpstreamProvider();
            var runner = CreateRunner(
                spyProvider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, new string('超', 200), 40, null);
            var events = new List<ChatStreamEvent>();
            await foreach (var evt in runner.RunAsync(prepared, "wc:budget", 5, requestedMaxContextTokens: 50))
            {
                events.Add(evt);
            }

            // 超出预算时必须立即短路：上游模型调用次数严格为 0，仅发一次 context_budget_exceeded，不发 turn_finished
            Assert.Equal(0, spyProvider.UpstreamCalls);
            Assert.Single(events, e => e.Event == "error" && e.Code == "context_budget_exceeded");
            Assert.DoesNotContain(events, e => e.Event == "turn_finished");
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task AgentTurnRunner_BoundsRetainedToolScreenshotsToLatestTwoAcrossRounds()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-shots-cap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-shots", "deepseek-flash", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-shots", "截图上限测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:shots", "proj-shots", [Decl("capture_app_view")]);

            var multiShotProvider = new MultiRoundScreenshotProvider();
            var runner = CreateRunner(
                multiShotProvider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "连续截三次图后总结", 40, null);
            var reply = new StringBuilder();
            await foreach (var evt in runner.RunAsync(prepared, "wc:shots", 6))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    _ = Task.Run(async () =>
                    {
                        var shot = DataUrlAttachmentCodec.Decode($"{callId}.png", "image/png", SamplePngDataUrl, 68);
                        while (!broker.TryComplete("wc:shots", callId, $"shot {callId}", false, [shot]))
                        {
                            await Task.Delay(5);
                        }
                    });
                }
                else if (evt.Event == "message_delta")
                {
                    reply.Append(evt.Content);
                }
            }

            // 连续 3 轮工具截图后，第 4 次发往上游模型时最多保留最新 2 张合成截图，防止历史截图无限堆积
            Assert.Equal(2, multiShotProvider.FinalSyntheticImageCount);
            Assert.Equal("已完成有界截图检查", reply.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task AgentTurnRunner_ThreeConsecutiveAllFailedRounds_TripsCircuitBreakerOnceAndStops()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-stuck-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-stuck", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-stuck", "连续三轮全败熔断测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:stuck", "proj-stuck", [Decl("read_missing")]);

            var provider = new AlwaysFailingRoundsProvider();
            var runner = CreateRunner(
                provider,
                aiSettings,
                store,
                [],
                broker);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "反复读不存在的文件", 40, null);
            var events = new List<ChatStreamEvent>();

            await foreach (var evt in runner.RunAsync(prepared, "wc:stuck", 10))
            {
                events.Add(evt);
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    _ = Task.Run(async () =>
                    {
                        while (!broker.TryComplete("wc:stuck", callId, "ENOENT", failed: true))
                        {
                            await Task.Delay(5);
                        }
                    });
                }
            }

            Assert.Equal(3, provider.ModelCalls);
            Assert.Single(events, e => e.Event == "error" && e.Code == "tool_stuck");
            Assert.DoesNotContain(events, e => e.Event == "turn_finished");
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class AlwaysFailingRoundsProvider : IAiClientProvider, IChatClient
    {
        public int ModelCalls { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", false, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ModelCalls++;
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, [
                new FunctionCallContent($"fail-r{ModelCalls}-a", "read_missing"),
                new FunctionCallContent($"fail-r{ModelCalls}-b", "read_missing")
            ]);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class ConcurrentBatchFailureRecoveryProvider : IAiClientProvider, IChatClient
    {
        public int ModelCalls { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", false, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ModelCalls++;
            await Task.Yield();
            if (ModelCalls == 1)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("call-f1", "read_a"),
                    new FunctionCallContent("call-f2", "read_b"),
                    new FunctionCallContent("call-f3", "read_c")
                ]);
                yield break;
            }

            if (ModelCalls == 2)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("call-recover", "read_a")
                ]);
                yield break;
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, "并发失败后已成功自纠恢复");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class CountingUpstreamProvider : IAiClientProvider, IChatClient
    {
        public int UpstreamCalls { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", false, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            UpstreamCalls++;
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, "should not be reached");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class MultiRoundScreenshotProvider : IAiClientProvider, IChatClient
    {
        private int _round;
        public int FinalSyntheticImageCount { get; private set; }

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", true, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var list = messages.ToList();
            _round++;
            await Task.Yield();
            if (_round <= 3)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent($"shot-call-{_round}", "capture_app_view")
                ]);
                yield break;
            }

            FinalSyntheticImageCount = list.Count(m =>
                m.AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "已完成有界截图检查");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task StudyModeWorkflow_IsolatesWorkspaceWriteTools_ConfirmsCurriculumViaRequestPort_PersistsState_AndAdvancesOnMastery()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-agent-study-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-study", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("proj-study", "Study 模式闭环测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:study", "proj-study", [
                Decl("read_file"),
                Decl("write_file"),
                Decl("run_command"),
                Decl("pencil_create_knowledge_map")
            ]);

            var studyProvider = new StudyWorkflowInspectProvider();
            var runner = CreateRunner(
                studyProvider,
                aiSettings,
                store,
                [],
                broker);

            // Round 1：开课建图 → RequestPort 暂停 → 跳过 u1、从 u2 开始 → 落盘 StudyState 并讲解 u2
            var prepared1 = await sessions.PrepareTurnAsync(created.Id, "我想系统学习 FunctionInvokingChatClient", 40, null);
            var studyWaiters = new Dictionary<string, TaskCompletionSource<StudyPlanDecisionDto>>();
            StudyPlanProposalDto? receivedProposal = null;
            StudyStateDto? latestState = null;
            var reply1 = new StringBuilder();

            await foreach (var evt in runner.RunAsync(
                prepared1,
                "wc:study",
                10,
                mode: "study",
                registerStudyWaiter: reqId =>
                {
                    var tcs = new TaskCompletionSource<StudyPlanDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
                    studyWaiters[reqId] = tcs;
                    return tcs;
                }))
            {
                if (evt.Event == "study_plan_requested" && evt.StudyPlan is { } proposal)
                {
                    receivedProposal = proposal;
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(15);
                        studyWaiters[proposal.RequestId].TrySetResult(new StudyPlanDecisionDto(
                            Approved: true,
                            SkippedUnitIds: ["u1"],
                            StartUnitId: "u2",
                            CustomInput: "重点结合并发调用链讲解"));
                    });
                }
                else if (evt.Event == "study_state_updated" && evt.StudyState is { } st)
                {
                    latestState = st;
                }
                else if (evt.Event == "message_delta")
                {
                    reply1.Append(evt.Content);
                }
            }

            // 验证物理工具隔离：允许 read_file 与 OpenPencil 知识图谱工具，屏蔽 write_file 与 run_command
            Assert.Contains("read_file", studyProvider.CurriculumToolNames);
            Assert.Contains("pencil_create_knowledge_map", studyProvider.CurriculumToolNames);
            Assert.DoesNotContain("write_file", studyProvider.CurriculumToolNames);
            Assert.DoesNotContain("run_command", studyProvider.CurriculumToolNames);

            Assert.NotNull(receivedProposal);
            Assert.Equal(2, receivedProposal!.Units.Count);
            Assert.NotNull(latestState);
            Assert.Equal("learning", latestState!.Phase);
            Assert.Equal("skipped", latestState.Units[0].Mastery);
            Assert.Equal("in_progress", latestState.Units[1].Mastery);
            Assert.Contains("为什么需要包装为 AIFunction", latestState.LastQuestion ?? string.Empty);

            // 验证跨回合持久化：从 SQLite 重新读取 StudyState
            var studyRepo = new SessionStudyStateRepository(store);
            var persisted = await studyRepo.LoadAsync(created.Id, CancellationToken.None);
            Assert.NotNull(persisted);
            Assert.Equal(1, persisted!.CurrentUnitIndex);

            // Round 2：学习者提交作答 → Evaluator 判定 mastered → 所有单元完成并进入 Synthesis 复盘
            var prepared2 = await sessions.PrepareTurnAsync(created.Id, "因为 FunctionInvokingChatClient 只识别 AIFunction 抽象", 40, null);
            var reply2 = new StringBuilder();
            await foreach (var evt in runner.RunAsync(prepared2, "wc:study", 10, mode: "study"))
            {
                if (evt.Event == "study_state_updated" && evt.StudyState is { } st)
                {
                    latestState = st;
                }
                else if (evt.Event == "message_delta")
                {
                    reply2.Append(evt.Content);
                }
            }

            Assert.Equal("completed", latestState!.Phase);
            Assert.Equal("mastered", latestState.Units[1].Mastery);
            Assert.Contains("全局复盘完成", reply2.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class StudyWorkflowInspectProvider : IAiClientProvider, IChatClient
    {
        private int _callIndex;
        public List<string> CurriculumToolNames { get; } = [];

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", false, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _callIndex++;
            await Task.Yield();
            if (_callIndex == 1)
            {
                CurriculumToolNames.AddRange((options?.Tools ?? []).Select(t => t.Name));
                yield return new ChatResponseUpdate(ChatRole.Assistant, """
                    {
                      "learningObjective": "掌握 FunctionInvokingChatClient 工具循环机制",
                      "summary": "从适配器抽象到并发循环的二阶段路线",
                      "units": [
                        { "id": "u1", "concept": "Function Calling 基础", "objective": "理解工具声明协议", "prerequisites": [], "presentationType": "mermaid_flow" },
                        { "id": "u2", "concept": "AIFunction 适配与并发执行", "objective": "理解 AgentToolAdapters 包装原因", "prerequisites": ["u1"], "presentationType": "mermaid_sequence" }
                      ],
                      "graph": {
                        "nodes": [
                          { "id": "u1", "label": "Function Calling", "summary": "模型工具声明协议", "unitId": "u1" },
                          { "id": "u2", "label": "AIFunction 适配", "summary": "跨进程工具包装执行", "unitId": "u2" }
                        ],
                        "edges": [
                          { "from": "u1", "to": "u2", "label": "支撑" }
                        ]
                      },
                      "question": "请确认学习路线"
                    }
                    """);
                yield break;
            }

            if (_callIndex == 2)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, "本节讲解 AIFunction 适配机制。\n**思考题**：为什么需要包装为 AIFunction 而不是直接传 IClientTool？");
                yield break;
            }

            if (_callIndex == 3)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, """
                    {
                      "intent": "answer",
                      "mastery": "mastered",
                      "strengths": "准确指出了框架只识别 AIFunction 抽象",
                      "gaps": "",
                      "nextAction": "advance",
                      "briefFeedback": "理解到位！"
                    }
                    """);
                yield break;
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, "全局复盘完成：已串联 Function Calling 到 AIFunction 并发执行全链路。");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public void StudyCurriculum_StripsLeakedDsmlToolMarkup_FromFallbackSummary()
    {
        const string leakedAscii =
            """< | DSML | calls> < | DSML | invoke name="fs_node_read_file"> < | DSML | parameter name="path" string="true">/apps/packages/remote-sdk/src/maf.ts</ | DSML | parameter> </ | DSML | invoke> </ | DSML | calls>""";
        const string leakedFullwidth =
            """<｜DSML｜function_calls><｜DSML｜invoke name="fs_node_read_file"><｜DSML｜parameter name="path" string="true">foo.cs</｜DSML｜parameter></｜DSML｜invoke></｜DSML｜function_calls>""";

        Assert.Equal(string.Empty, AgentMessageFactory.StripLeakedToolMarkup(leakedAscii));
        Assert.Equal(string.Empty, AgentMessageFactory.StripLeakedToolMarkup(leakedFullwidth));
        Assert.Equal("保留正文", AgentMessageFactory.StripLeakedToolMarkup("保留正文\n" + leakedFullwidth));

        var parser = new LlmStructuredOutputParser();
        var parsed = parser.ParseCurriculum(leakedAscii);
        var proposal = new CurriculumValidator().ValidateOrFallback(
            parsed.IsSuccess ? parsed.Value : null,
            parser.SanitizePlainText(leakedAscii));
        Assert.DoesNotContain("DSML", proposal.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("已生成三阶段脚手架学习路线。", proposal.Summary);
    }
}
