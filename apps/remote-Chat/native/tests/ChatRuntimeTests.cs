using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Maf.Chat.Application;
using Maf.Chat.Domain;
using Maf.Chat.Infrastructure;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using OpenAI;
using Xunit;

namespace Maf.Chat.Tests;

public sealed class ChatRuntimeTests
{
    [Fact]
    public void AiSettings_RejectsNonHttpScheme()
    {
        var settings = new AiSettings();
        Assert.Throws<InputValidationException>(() => settings.Update("file:///C:/secret", "sk-1", "gpt-4o", null));
        Assert.Throws<AiProviderNotConfiguredException>(() => settings.Update("https://api.openai.com/v1", "  ", "gpt-4o", null));

        var saved = settings.Update("https://api.openai.com/v1/", "sk-1", "gpt-4o", TimeSpan.FromSeconds(30));
        Assert.Equal("https://api.openai.com/v1", saved.Endpoint);
    }

    [Fact]
    public void SearchSettings_BlocksEndpointChangeWithoutNewApiKey()
    {
        var settings = new SearchSettings();
        settings.Update("deepseek", "sk-real-secret", "https://api.deepseek.com/v1", 5);

        // 仅修改条数、不改地址时允许留空沿用旧 Key
        var updatedCount = settings.Update("deepseek", "", "https://api.deepseek.com/v1", 10);
        Assert.Equal(10, updatedCount.MaxResults);
        Assert.Equal("sk-real-secret", updatedCount.ApiKey);

        // 修改 Endpoint 但不重填 Key 时必须拦截，防止 Bearer Token 外泄
        Assert.Throws<InputValidationException>(() =>
            settings.Update("deepseek", "", "https://evil.example.com/v1", 10));
    }

    [Fact]
    public void ChatContextWindow_KeepsSyntheticImageInSameTurnGroup()
    {
        var oldUser = new ChatMessage(ChatRole.User, new string('a', 3000));
        var oldAssistant = new ChatMessage(ChatRole.Assistant, new string('b', 3000));
        var currentUser = new ChatMessage(ChatRole.User, "请看截图修改按钮");
        var toolImage = new ChatMessage(ChatRole.User, "工具截图")
        {
            AdditionalProperties = new AdditionalPropertiesDictionary { [ContextMetadataKeys.SyntheticImageFlag] = true }
        };

        var trimmer = new SlidingGroupContextTrimmer(new HeuristicTokenEstimator());
        var trimmed = trimmer.Trim([oldUser, oldAssistant, currentUser, toolImage], budgetTokens: 500);

        Assert.Equal(2, trimmed.Messages.Count);
        Assert.Same(currentUser, trimmed.Messages[0]);
        Assert.Same(toolImage, trimmed.Messages[1]);
    }

    [Fact]
    public async Task SqliteStore_NarrowUpdate_DoesNotClobberLastSequence()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-chat-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteConversationStore();
            store.Initialize(tempDir);

            var conv = Conversation.Create("初始标题", "gpt-4o");
            await store.InsertAsync(conv);

            await store.PersistTurnAsync(new ChatTurnPersistRecord(
                conv.Id,
                "gpt-4o",
                "第一轮问题",
                "第一轮回答",
                [],
                new TokenUsage(10, 20),
                null));

            // 模拟前端用旧聚合状态并发执行重命名与置顶
            await store.UpdateTitleAsync(conv.Id, "手动重命名");
            await store.UpdatePinnedAsync(conv.Id, true);

            var reloaded = await store.GetAsync(conv.Id);
            Assert.NotNull(reloaded);
            Assert.Equal("手动重命名", reloaded!.Title);
            Assert.True(reloaded.IsPinned);
            Assert.Equal(2, reloaded.LastSequence);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private const string SamplePngDataUrl =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

    [Fact]
    public void AiSettings_PersistsToSqlite_ReusesSavedApiKeyOnModelChange_AndBlocksEndpointChangeWithoutNewKey()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-chat-ai-persist-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteConversationStore();
            store.Initialize(tempDir);

            var settings = new AiSettings(store);
            settings.Update("https://api.deepseek.com/v1", "sk-persisted-secret", "deepseek-chat", null);

            // 模拟应用重启：新建 AiSettings 实例必须从 SQLite 自动回显之前保存的配置
            var reloaded = new AiSettings(store);
            Assert.Equal("https://api.deepseek.com/v1", reloaded.Current.Endpoint);
            Assert.Equal("deepseek-chat", reloaded.Current.ModelId);
            Assert.Equal("sk-persisted-secret", reloaded.Current.ApiKey);

            // 前端仅修改模型 ID 为 deepseek-flash（API Key 输入框留空）时，直接沿用库里保存的 Key 并落盘
            var updatedModel = reloaded.Update("https://api.deepseek.com/v1", "", "deepseek-flash", null);
            Assert.Equal("deepseek-flash", updatedModel.ModelId);
            Assert.Equal("sk-persisted-secret", updatedModel.ApiKey);
            Assert.Equal("deepseek-flash", new AiSettings(store).Current.ModelId);

            // 变更 Base URL 但不重填 Key 时必须拦截，防止 Bearer Key 外泄
            Assert.Throws<InputValidationException>(() =>
                reloaded.Update("https://evil.example.com/v1", "", "deepseek-flash", null));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task MultiTurnImage_SendsRawImageBytesForDeepSeekFlash_WithoutTextDegradation()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-chat-img-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteConversationStore();
            store.Initialize(tempDir);

            var aiSettings = new AiSettings(store);
            aiSettings.Update("https://api.deepseek.com/v1", "sk-real", "deepseek-flash", null);
            var service = new ConversationService(store, aiSettings);
            var conv = await service.CreateAsync("看图会话", null);

            var capturedBodies = new List<string>();
            var handler = new StubSseHandler(reqBody =>
            {
                capturedBodies.Add(reqBody);
                return "data: {\"id\":\"1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"我看到了图片内容\"}}]}\n\ndata: [DONE]\n\n";
            });
            var provider = new TransportClientProvider(handler);
            var estimator = new HeuristicTokenEstimator();
            var runner = new ChatTurnRunner(
                provider,
                aiSettings,
                store,
                [],
                new SlidingGroupContextTrimmer(estimator),
                estimator,
                new MafChatAgentRunner(),
                writer => new ChannelChatEventPublisher(writer),
                NullLogger<ChatTurnRunner>.Instance);

            // 第 1 轮：配置 deepseek-flash（即使指向 api.deepseek.com）发送附图，必须原样直传 image_url，绝不退化为纯文本提示
            var att = new ChatAttachment("pixel.png", "image/png", SamplePngDataUrl, 68);
            var turn1 = await service.PrepareTurnAsync(conv.Id, "你能看得到这张图片吗", 40, [att]);
            await foreach (var _ in runner.RunAsync(turn1)) { }

            Assert.Single(capturedBodies);
            Assert.Contains("\"model\":\"deepseek-flash\"", capturedBodies[0]);
            Assert.Contains("image_url", capturedBodies[0]);
            Assert.Contains("data:image/png;base64,", capturedBodies[0]);
            Assert.DoesNotContain("不支持多模态图片输入", capturedBodies[0]);

            // 第 2 轮：追问时历史轮里的图片字节同样保留在上下文中
            var turn2 = await service.PrepareTurnAsync(conv.Id, "再仔细描述一下", 40, null);
            await foreach (var _ in runner.RunAsync(turn2)) { }

            Assert.Equal(2, capturedBodies.Count);
            Assert.Contains("image_url", capturedBodies[1]);
            Assert.Contains("再仔细描述一下", capturedBodies[1]);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ChatTurnRunner_DefaultsToUnlimitedContext_AndHonorsExplicitMaxContextTokens()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-chat-budget-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SqliteConversationStore();
            store.Initialize(tempDir);
            var aiSettings = new AiSettings();
            aiSettings.Update("https://gateway.example.com/v1", "sk-1", "gpt-4o", null);
            var service = new ConversationService(store, aiSettings);
            var conv = await service.CreateAsync("预算测试", null);

            var handler = new StubSseHandler(_ =>
                "data: {\"id\":\"1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"大上下文通过\"}}]}\n\ndata: [DONE]\n\n");
            var provider = new TransportClientProvider(handler);
            var estimator = new HeuristicTokenEstimator();
            var runner = new ChatTurnRunner(
                provider,
                aiSettings,
                store,
                [],
                new SlidingGroupContextTrimmer(estimator),
                estimator,
                new MafChatAgentRunner(),
                writer => new ChannelChatEventPublisher(writer),
                NullLogger<ChatTurnRunner>.Instance);

            // 构造超过 30,000 估算 token 的大文本（宽字符 1 字 = 1 token）
            var largeChinesePrompt = new string('中', 30_000);
            var turn = new PreparedChatTurn(
                conv.Id,
                conv.Title,
                "gpt-4o",
                [new ChatTurnMessage("user", largeChinesePrompt)]);

            // 1. 默认不限制：BudgetTokens 为 null，超过 24,000 也不会报 context_budget_exceeded
            ChatStreamEvent? startedUnlimited = null;
            ChatStreamEvent? errorUnlimited = null;
            var replyUnlimited = new StringBuilder();
            await foreach (var evt in runner.RunAsync(turn, requestedMaxContextTokens: null))
            {
                if (evt.Event == "turn_started") startedUnlimited = evt;
                else if (evt.Event == "error") errorUnlimited = evt;
                else if (evt.Event == "message_delta") replyUnlimited.Append(evt.Content);
            }

            Assert.NotNull(startedUnlimited);
            Assert.Null(startedUnlimited!.BudgetTokens);
            Assert.True(startedUnlimited.EstimatedInputTokens >= 30_000);
            Assert.Null(errorUnlimited);
            Assert.Equal("大上下文通过", replyUnlimited.ToString());

            // 2. 用户显式设置 2,000 token 上限时：透传 BudgetTokens=2000 并触发 context_budget_exceeded 保护
            ChatStreamEvent? startedCapped = null;
            ChatStreamEvent? errorCapped = null;
            await foreach (var evt in runner.RunAsync(turn, requestedMaxContextTokens: 2_000))
            {
                if (evt.Event == "turn_started") startedCapped = evt;
                else if (evt.Event == "error") errorCapped = evt;
            }

            Assert.NotNull(startedCapped);
            Assert.Equal(2_000, startedCapped!.BudgetTokens);
            Assert.NotNull(errorCapped);
            Assert.Equal("context_budget_exceeded", errorCapped!.Code);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class StubSseHandler(Func<string, string> responder) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var sse = responder(body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
            };
        }
    }

    private sealed class TransportClientProvider(HttpMessageHandler handler) : IAiClientProvider
    {
        private readonly AiClientProvider _inner = new();
        private readonly HttpClient _http = new(handler);

        public IChatClient CreateClient(AiConfig config)
        {
            var options = new OpenAIClientOptions
            {
                Endpoint = new Uri(config.Endpoint),
                Transport = new HttpClientPipelineTransport(_http)
            };
            return new OpenAIClient(new ApiKeyCredential(config.ApiKey), options)
                .GetChatClient(config.ModelId)
                .AsIChatClient();
        }

        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => _inner.ResolveAdapter(endpoint, modelId);
    }
}
