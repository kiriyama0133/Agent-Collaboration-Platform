using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class AgentRuntimeTests
{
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
            ChatAttachment.ValidateList([new ChatAttachment("x.svg", "image/svg+xml", "data:image/svg+xml;base64,PHN2Zz4=", 10)]));

        Assert.Throws<InputValidationException>(() =>
            ChatAttachment.ValidateList([new ChatAttachment("x.png", "image/png", "data:image/png;base64,AAAA", -5)]));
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
            AdditionalProperties = new AdditionalPropertiesDictionary { [AgentContextWindow.SyntheticImageFlag] = true }
        };

        var trimmed = AgentContextWindow.Trim([oldTurn, currentQuestion, toolCall, toolRes, screenshot], budgetTokens: 600);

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
            var runner = new AgentTurnRunner(
                fakeProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

            var userImg = new ChatAttachment("upload.png", "image/png", SamplePngDataUrl, 68);
            var prepared = await sessions.PrepareTurnAsync(created.Id, "看看附图并截图核对", 40, [userImg]);

            var toolResults = new List<string>();
            var reply = new StringBuilder();
            await foreach (var evt in runner.RunAsync(prepared, "wc:test", 5))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    _ = Task.Run(async () =>
                    {
                        var shot = new ChatAttachment("shot.png", "image/png", SamplePngDataUrl, 68);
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
                m.AdditionalProperties?.ContainsKey(AgentContextWindow.SyntheticImageFlag) == true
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
            var runner = new AgentTurnRunner(
                planProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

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
            var runner = new AgentTurnRunner(
                parallelProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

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
            var runner = new AgentTurnRunner(
                inspectProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance,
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
                m.AdditionalProperties?.ContainsKey(AgentContextWindow.SyntheticImageFlag) == true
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
            var runner = new AgentTurnRunner(
                provider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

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
            var runner = new AgentTurnRunner(
                spyProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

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
            var runner = new AgentTurnRunner(
                multiShotProvider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "连续截三次图后总结", 40, null);
            var reply = new StringBuilder();
            await foreach (var evt in runner.RunAsync(prepared, "wc:shots", 6))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    _ = Task.Run(async () =>
                    {
                        var shot = new ChatAttachment($"{callId}.png", "image/png", SamplePngDataUrl, 68);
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
            var runner = new AgentTurnRunner(
                provider,
                aiSettings,
                store,
                [],
                broker,
                NullLogger<AgentTurnRunner>.Instance);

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
                m.AdditionalProperties?.ContainsKey(AgentContextWindow.SyntheticImageFlag) == true);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "已完成有界截图检查");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
