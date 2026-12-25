using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Maf.Design.Application;
using Maf.Design.Application.Services;
using Maf.Design.Domain;
using Maf.Design.Infrastructure;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Maf.Design.Tests;

public sealed class DesignRuntimeTests
{
    [Fact]
    public void ClientToolBroker_IsolatesToolsPerCanvasOnSameConnection()
    {
        var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
        broker.Register("wc:1", "openpencil:canvas-a", [Decl("pencil_draw_frame"), Decl("9invalid")]);
        broker.Register("wc:1", "openpencil:canvas-b", [Decl("pencil_export_svg")]);

        var toolsA = broker.Resolve("wc:1", "openpencil:canvas-a");
        var toolsB = broker.Resolve("wc:1", "openpencil:canvas-b");

        Assert.Single(toolsA);
        Assert.Equal("pencil_draw_frame", toolsA[0].Definition.Name);
        Assert.Single(toolsB);
        Assert.Equal("pencil_export_svg", toolsB[0].Definition.Name);
        Assert.Empty(broker.Resolve("wc:1", "openpencil:canvas-c"));
    }

    [Fact]
    public void DeriveTitle_StripsOpenPencilCanvasContextSuffix()
    {
        var raw = "画一个登录页卡片\n\n[当前 OpenPencil 画布：首页 (c1)，开始绘制前请先按需调用 pencil_get_style_guide 读取对应风格规范]";
        Assert.Equal("画一个登录页卡片", SessionService.DeriveTitle(raw));
    }

    [Fact]
    public async Task DesignSession_IsolatesByCanvasIdInSqlite()
    {
        Assert.Throws<InputValidationException>(() => DesignSession.Create("", "title", "gpt-4o"));

        var tempDir = Path.Combine(Path.GetTempPath(), "maf-design-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            await store.InsertAsync(DesignSession.Create("openpencil:c1", "Canvas 1", "gpt-4o"));
            await store.InsertAsync(DesignSession.Create("openpencil:c2", "Canvas 2", "gpt-4o"));

            var c1List = await store.ListAsync("openpencil:c1");
            Assert.Single(c1List);
            Assert.Equal("Canvas 1", c1List[0].Title);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task DesignTurnRunner_ExecutesMultipleCanvasToolsConcurrently_AndAcceptsOutOfOrderParallelCompletions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-design-parallel-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings();
            aiSettings.Update("https://api.deepseek.com/v1", "sk-design", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("openpencil:c-parallel", "并行画布测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:design-parallel", "openpencil:c-parallel", [Decl("pencil_draw_frame"), Decl("pencil_draw_text")]);

            var parallelProvider = new ParallelCanvasToolsInspectProvider();
            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var runner = new DesignTurnRunner(
                parallelProvider,
                aiSettings,
                store,
                broker,
                trimmer,
                estimator,
                [new DirectDesignWorkflowStrategy(), new DesignPlanWorkflow(new LlmDesignPlanParser(), new DesignPlanValidator())],
                builder => new MafDesignAgentRunner(builder),
                writer => new ChannelChatEventPublisher(writer),
                NullLogger<DesignTurnRunner>.Instance);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "并行绘制卡片与标题", 40, null);
            var receivedCallIds = new List<string>();
            var reply = new StringBuilder();

            await foreach (var evt in runner.RunAsync(prepared, "wc:design-parallel", 5))
            {
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    receivedCallIds.Add(callId);
                    if (receivedCallIds.Count == 2)
                    {
                        var firstId = receivedCallIds[0];
                        var secondId = receivedCallIds[1];
                        _ = Task.Run(async () =>
                        {
                            while (!broker.TryComplete("wc:design-parallel", secondId, "text-node-created", false))
                            {
                                await Task.Delay(5);
                            }
                            while (!broker.TryComplete("wc:design-parallel", firstId, "frame-node-created", false))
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
            Assert.Contains("frame-node-created", parallelProvider.JoinedToolResults);
            Assert.Contains("text-node-created", parallelProvider.JoinedToolResults);
            Assert.Equal("画布并行绘制完成", reply.ToString());
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class ParallelCanvasToolsInspectProvider : IAiClientProvider, IChatClient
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
                    new FunctionCallContent("call-d1", "pencil_draw_frame"),
                    new FunctionCallContent("call-d2", "pencil_draw_text")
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
            yield return new ChatResponseUpdate(ChatRole.Assistant, "画布并行绘制完成");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private static ClientToolDeclaration Decl(string name, string schema = """{"type":"object","properties":{}}""")
        => new(name, $"desc {name}", JsonDocument.Parse(schema).RootElement.Clone());

    [Fact]
    public async Task DesignTurnRunner_ConcurrentBatchFailuresInSingleRound_DoNotPrematurelyTripCircuitBreaker()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-design-batch-fail-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteSessionStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings();
            aiSettings.Update("https://api.deepseek.com/v1", "sk-design", "deepseek-chat", null);
            var sessions = new SessionService(store, aiSettings);
            var created = await sessions.CreateAsync("openpencil:c-batch", "并发失败恢复测试", null);

            var broker = new ClientToolBroker(NullLogger<ClientToolBroker>.Instance);
            broker.Register("wc:design-batch", "openpencil:c-batch", [Decl("pencil_get_nodes"), Decl("pencil_update_nodes"), Decl("pencil_check_layout")]);

            var provider = new DesignBatchFailureRecoveryProvider();
            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var runner = new DesignTurnRunner(
                provider,
                aiSettings,
                store,
                broker,
                trimmer,
                estimator,
                [new DirectDesignWorkflowStrategy(), new DesignPlanWorkflow(new LlmDesignPlanParser(), new DesignPlanValidator())],
                builder => new MafDesignAgentRunner(builder),
                writer => new ChannelChatEventPublisher(writer),
                NullLogger<DesignTurnRunner>.Instance);

            var prepared = await sessions.PrepareTurnAsync(created.Id, "批量查节点并修复", 40, null);
            var events = new List<ChatStreamEvent>();

            await foreach (var evt in runner.RunAsync(prepared, "wc:design-batch", 6))
            {
                events.Add(evt);
                if (evt.Event == "tool_call" && evt.ToolCallId is { } callId)
                {
                    var isRecovery = callId == "design-ok";
                    _ = Task.Run(async () =>
                    {
                        while (!broker.TryComplete("wc:design-batch", callId, isRecovery ? "ok" : "node not found", failed: !isRecovery))
                        {
                            await Task.Delay(5);
                        }
                    });
                }
            }

            Assert.DoesNotContain(events, e => e.Event == "error" && e.Code == "tool_stuck");
            Assert.Equal("画布批量失败后已恢复", string.Concat(events.Where(e => e.Event == "message_delta").Select(e => e.Content)));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class DesignBatchFailureRecoveryProvider : IAiClientProvider, IChatClient
    {
        private int _calls;

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("deepseek", false, null, null);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _calls++;
            await Task.Yield();
            if (_calls == 1)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("df-1", "pencil_get_nodes"),
                    new FunctionCallContent("df-2", "pencil_update_nodes"),
                    new FunctionCallContent("df-3", "pencil_check_layout")
                ]);
                yield break;
            }

            if (_calls == 2)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [
                    new FunctionCallContent("design-ok", "pencil_get_nodes")
                ]);
                yield break;
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, "画布批量失败后已恢复");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
