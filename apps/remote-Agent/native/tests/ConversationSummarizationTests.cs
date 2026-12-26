using System.Runtime.CompilerServices;
using Maf.Agent.Application;
using Maf.Agent.Application.Services;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Maf.Agent.Tests;

public sealed class ConversationSummarizationTests
{
    private static (string TempDir, SqliteSessionStore Store, SqliteConversationSummaryRepository Repo, SessionService Sessions, AiSettings Ai, SummaryAiSettings SummaryAi) CreateEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "maf-summary-test-" + Guid.NewGuid().ToString("N"));
        var store = new SqliteSessionStore();
        store.Initialize(tempDir);

        var ai = new AiSettings(store);
        ai.Update("https://primary.example.com/v1", "sk-primary", "gpt-4o", null);
        var summaryAi = new SummaryAiSettings(store);
        var repo = new SqliteConversationSummaryRepository(store);
        var sessions = new SessionService(store, ai, DataUrlAttachmentCodec.ExtractFromContentJson, repo);
        return (tempDir, store, repo, sessions, ai, summaryAi);
    }

    private static void Cleanup(string tempDir)
    {
        try { Directory.Delete(tempDir, recursive: true); } catch { }
    }

    private static async Task SeedTurnsAsync(SqliteSessionStore store, Guid sessionId, int pairCount, int paddingChars = 0)
    {
        var pad = paddingChars > 0 ? new string('x', paddingChars) : string.Empty;
        for (var i = 1; i <= pairCount; i++)
        {
            await store.PersistTurnAsync(new AgentTurnPersistRecord(
                sessionId,
                "proj-sum",
                "gpt-4o",
                $"User turn {i} {pad}".Trim(),
                $"Assistant reply {i} {pad}".Trim(),
                [],
                null,
                null));
        }
    }

    // -------------------------------------------------------------------------
    // 1–5. Summary persistence
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Persistence_CreateLoadUpdateRejectStaleAndDeleteWithSession()
    {
        var (dir, store, repo, sessions, _, _) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "长对话测试", "gpt-4o");
            Assert.Null(await repo.LoadAsync(session.Id, CancellationToken.None));

            // 1. Create & 2. Load
            var created = await repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "S1: 覆盖前 4 条", 4, 1, "gpt-4o-mini", 120, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            Assert.Equal(1, created.Version);
            var loaded = await repo.LoadAsync(session.Id, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal("S1: 覆盖前 4 条", loaded!.Content);
            Assert.Equal(4, loaded.ThroughSequence);
            Assert.Equal(1, loaded.Version);

            // 3. Update with new coverage sequence
            var updated = await repo.SaveAsync(
                loaded with { Content = "S2: 覆盖前 8 条", ThroughSequence = 8, EstimatedTokens = 180 },
                expectedVersion: 1,
                CancellationToken.None);
            Assert.Equal(2, updated.Version);
            Assert.Equal(8, updated.ThroughSequence);

            // 4a. Reject stale version
            await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
                repo.SaveAsync(
                    loaded with { Content = "Stale overwrite", ThroughSequence = 10 },
                    expectedVersion: 1,
                    CancellationToken.None));

            // 4b. Reject backwards ThroughSequence
            await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
                repo.SaveAsync(
                    updated with { Content = "Backwards", ThroughSequence = 6 },
                    expectedVersion: 2,
                    CancellationToken.None));

            // 5. Delete session cleans up summary
            await sessions.DeleteAsync(session.Id, CancellationToken.None);
            Assert.Null(await repo.LoadAsync(session.Id, CancellationToken.None));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // 6–10. Context construction & sequence semantics
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ContextConstruction_NoSummaryIncludesAllOriginalMessagesAndCurrentInput()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "无摘要上下文", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 3); // seq 1..6

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var fakeClient = new FakeSummaryChatClient("should not be called");
            var summarizer = new MafConversationSummarizer(fakeClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepared = await sessions.PrepareTurnAsync(session.Id, "Current question", 40, null);
            var ctx = await manager.PrepareContextAsync(
                prepared,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 100_000),
                null,
                0,
                CancellationToken.None);

            Assert.False(ctx.Summarized);
            Assert.Equal(7, ctx.Messages.Count); // 6 original + 1 current user
            Assert.DoesNotContain(ctx.Messages, m => m.IsSummary);
            Assert.Equal("Current question", ctx.Messages[^1].Text);
            Assert.Equal(0, fakeClient.CallCount);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task ContextConstruction_ExistingSummaryLoadsOnlyMessagesAfterThroughSequenceWithoutDuplication()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "已有摘要上下文", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 5); // seq 1..10

            // S1 covers seq 1..6
            await repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "SUMMARY_S1_1_TO_6", 6, 1, "gpt-4o", 30, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var fakeClient = new FakeSummaryChatClient("unused");
            var summarizer = new MafConversationSummarizer(fakeClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepared = await sessions.PrepareTurnAsync(session.Id, "Current turn 6", 40, null);
            var ctx = await manager.PrepareContextAsync(
                prepared,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 100_000),
                null,
                0,
                CancellationToken.None);

            // Expected: S1 + M7,M8,M9,M10 + Current = 6 messages
            Assert.Equal(6, ctx.Messages.Count);
            Assert.True(ctx.Messages[0].IsSummary);
            Assert.Equal("SUMMARY_S1_1_TO_6", ctx.Messages[0].Text);
            Assert.Equal(new long?[] { 7, 8, 9, 10 }, ctx.Messages.Skip(1).Take(4).Select(m => m.Sequence).ToArray());
            Assert.DoesNotContain(ctx.Messages, m => m.Text.Contains("User turn 1") || m.Text.Contains("Assistant reply 3"));
            Assert.Equal("Current turn 6", ctx.Messages[^1].Text);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task IncrementalSummarization_IncludesPreviousSummaryAndPreservesOriginalHistory()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "增量摘要", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 6, paddingChars: 240); // seq 1..12

            // Existing S1 covers seq 1..4
            await repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "PREVIOUS_SUMMARY_S1_MARKER", 4, 1, "gpt-4o", 20, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var fakeClient = new FakeSummaryChatClient("INCREMENTAL_SUMMARY_S2");
            var summarizer = new MafConversationSummarizer(fakeClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepared = await sessions.PrepareTurnAsync(session.Id, "Latest user prompt", 40, null);
            var ctx = await manager.PrepareContextAsync(
                prepared,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 4_000, CompressionThresholdTokens: 300),
                null,
                0,
                CancellationToken.None);

            Assert.True(ctx.Summarized);
            Assert.Equal(1, fakeClient.CallCount);
            // Summarizer input must include previous S1
            Assert.Contains("PREVIOUS_SUMMARY_S1_MARKER", fakeClient.CapturedInputs[0]);
            // Current user message must never be swallowed by summarizer
            Assert.DoesNotContain("Latest user prompt", fakeClient.CapturedInputs[0]);

            // Persisted summary advanced to v2 and ThroughSequence > 4, < 12 (recent groups preserved)
            var persisted = await repo.LoadAsync(session.Id, CancellationToken.None);
            Assert.NotNull(persisted);
            Assert.Equal(2, persisted!.Version);
            Assert.Equal("INCREMENTAL_SUMMARY_S2", persisted.Content);
            Assert.InRange(persisted.ThroughSequence, 5, 11);

            // Original messages in SQLite are completely untouched (all 12 still exist)
            var allOriginal = await store.GetMessagesAfterSequenceAsync(session.Id, 0, CancellationToken.None);
            Assert.Equal(12, allOriginal.Count);

            // Final context starts with S2, followed only by seq > ThroughSequence, ending with current prompt
            Assert.True(ctx.Messages[0].IsSummary);
            Assert.Equal("INCREMENTAL_SUMMARY_S2", ctx.Messages[0].Text);
            Assert.All(ctx.Messages.Skip(1).Take(ctx.Messages.Count - 2), m => Assert.True(m.Sequence > persisted.ThroughSequence));
            Assert.Equal("Latest user prompt", ctx.Messages[^1].Text);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // 11. Tool-call/result group integrity via MAF Compaction
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MafSummarizer_PreservesAtomicToolCallResultGroups()
    {
        var (dir, _, _, _, ai, summaryAi) = CreateEnv();
        try
        {
            var estimator = new HeuristicTokenEstimator();
            var fakeClient = new FakeSummaryChatClient("SUMMARY_WITH_TOOLS");
            var summarizer = new MafConversationSummarizer(fakeClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);

            var unsummarized = new List<TurnMessage>
            {
                new("user", "Step 1 read file", Sequence: 1),
                new("assistant", "Step 1 result", Sequence: 2),
                new("user", "Step 2 edit file", Sequence: 3),
                new("assistant", "Step 2 result", Sequence: 4),
                new("user", "Step 3 test", Sequence: 5),
                new("assistant", "Step 3 result", Sequence: 6)
            };

            var outcome = await summarizer.SummarizeAsync(
                new SummarizationRequest(null, unsummarized, MinimumPreservedGroups: 2, ContextOptions: null),
                CancellationToken.None);

            Assert.True(outcome.Summarized);
            Assert.Equal("SUMMARY_WITH_TOOLS", outcome.SummaryContent);
            // Preserves last 2 groups (seq 5, 6), so coveredThrough must be 4 (not LastSequence 6!)
            Assert.Equal(4, outcome.CoveredThroughSequence);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // 12–18. Compression behavior, fallback, failure handling, cancellation
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Compression_TrimmingFallbackWorksWhenSummaryStillOverBudget()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "超预算裁剪兜底", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 5, paddingChars: 300); // seq 1..10

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            // Return a summary that is still huge so final context exceeds small budget
            var fakeClient = new FakeSummaryChatClient(new string('S', 900));
            var summarizer = new MafConversationSummarizer(fakeClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepared = await sessions.PrepareTurnAsync(session.Id, "Final question", 40, null);
            var ctx = await manager.PrepareContextAsync(
                prepared,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 400, CompressionThresholdTokens: 200),
                null,
                0,
                CancellationToken.None);

            Assert.True(ctx.Summarized);
            Assert.True(ctx.DroppedMessages > 0);
            Assert.Equal("Final question", ctx.Messages[^1].Text);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task Compression_SummarizationFailurePreservesOldSummaryAndFallsBackToTrimming()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "摘要失败容错", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 5, paddingChars: 240); // seq 1..10

            var oldSummary = await repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "OLD_INTACT_SUMMARY", 2, 1, "gpt-4o", 20, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var failingClient = new FailingChatClient(new InvalidOperationException("upstream 500"));
            var summarizer = new MafConversationSummarizer(failingClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepared = await sessions.PrepareTurnAsync(session.Id, "Current ask", 40, null);
            var ctx = await manager.PrepareContextAsync(
                prepared,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 600, CompressionThresholdTokens: 200),
                null,
                0,
                CancellationToken.None);

            Assert.False(ctx.Summarized);
            Assert.Equal("Current ask", ctx.Messages[^1].Text);

            // Old summary remains completely intact
            var afterFailure = await repo.LoadAsync(session.Id, CancellationToken.None);
            Assert.NotNull(afterFailure);
            Assert.Equal(oldSummary.Content, afterFailure!.Content);
            Assert.Equal(oldSummary.Version, afterFailure.Version);
            Assert.Equal(oldSummary.ThroughSequence, afterFailure.ThroughSequence);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task Compression_CancellationPropagatesCorrectly()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "取消传播", "gpt-4o");
            await SeedTurnsAsync(store, session.Id, pairCount: 5, paddingChars: 240);

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var slowClient = new SlowCancellingChatClient();
            var summarizer = new MafConversationSummarizer(slowClient, ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            using var cts = new CancellationTokenSource();
            var prepared = await sessions.PrepareTurnAsync(session.Id, "Cancel me", 40, null);
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                manager.PrepareContextAsync(
                    prepared,
                    new ProviderAdapter("openai", false, null, null),
                    trimmer,
                    new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 4_000, CompressionThresholdTokens: 200),
                    null,
                    0,
                    cts.Token));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // 19–20. Concurrency & session isolation
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Concurrency_SimultaneousInsertsAndUpdatesCannotSilentlyOverwrite()
    {
        var (dir, _, repo, sessions, _, _) = CreateEnv();
        try
        {
            var session = await sessions.CreateAsync("proj-sum", "并发锁测试", "gpt-4o");

            // Two simultaneous first-time inserts: exactly 1 succeeds, 1 throws ConcurrencyConflictException
            var t1 = repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "Turn A", 4, 1, "gpt-4o", 50, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);
            var t2 = repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, session.Id, "Turn B", 4, 1, "gpt-4o", 50, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            var results = await Task.WhenAll(
                t1.ContinueWith(t => (Ok: t.IsCompletedSuccessfully, Ex: t.Exception?.InnerException)),
                t2.ContinueWith(t => (Ok: t.IsCompletedSuccessfully, Ex: t.Exception?.InnerException)));

            Assert.Equal(1, results.Count(r => r.Ok));
            Assert.Equal(1, results.Count(r => r.Ex is ConcurrencyConflictException));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact]
    public async Task Isolation_SeparateSessionsNeverShareSummaryState()
    {
        var (dir, store, repo, sessions, ai, summaryAi) = CreateEnv();
        try
        {
            var sA = await sessions.CreateAsync("proj-sum", "Session A", "gpt-4o");
            var sB = await sessions.CreateAsync("proj-sum", "Session B", "gpt-4o");
            await SeedTurnsAsync(store, sA.Id, pairCount: 2);
            await SeedTurnsAsync(store, sB.Id, pairCount: 2);

            await repo.SaveAsync(
                new ConversationSummaryDto(Guid.Empty, sA.Id, "SECRET_SUMMARY_A", 2, 1, "gpt-4o", 20, DateTime.UtcNow, DateTime.UtcNow),
                expectedVersion: 0,
                CancellationToken.None);

            var estimator = new HeuristicTokenEstimator();
            var trimmer = new SlidingGroupContextTrimmer(estimator);
            var summarizer = new MafConversationSummarizer(new FakeSummaryChatClient("x"), ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);
            var manager = new ConversationContextManager(store, repo, summarizer, NullLogger<ConversationContextManager>.Instance);

            var prepB = await sessions.PrepareTurnAsync(sB.Id, "Question B", 40, null);
            var ctxB = await manager.PrepareContextAsync(
                prepB,
                new ProviderAdapter("openai", false, null, null),
                trimmer,
                new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 100_000),
                null,
                0,
                CancellationToken.None);

            Assert.Null(ctxB.ActiveSummary);
            Assert.DoesNotContain(ctxB.Messages, m => m.Text.Contains("SECRET_SUMMARY_A"));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // 21–24. Configuration & budget constraints
    // -------------------------------------------------------------------------

    [Fact]
    public void Configuration_ResolvesFollowPrimaryAndCustomAndRejectsInvalidAndClampsBudget()
    {
        var (dir, _, _, _, ai, summaryAi) = CreateEnv();
        try
        {
            var estimator = new HeuristicTokenEstimator();
            var summarizer = new MafConversationSummarizer(new FakeSummaryChatClient("ok"), ai, summaryAi, estimator, NullLogger<MafConversationSummarizer>.Instance);

            // 21. FollowPrimaryModel resolves primary model
            var primaryResolved = summarizer.ResolveAiConfig(new ContextOptionsDto(SummaryModelMode: SummaryModelModes.FollowPrimary));
            Assert.Equal("https://primary.example.com/v1", primaryResolved.Endpoint);
            Assert.Equal("gpt-4o", primaryResolved.ModelId);

            // 23. Invalid custom model configuration (no credentials saved yet) is rejected
            Assert.Throws<InputValidationException>(() =>
                summarizer.ResolveAiConfig(new ContextOptionsDto(SummaryModelMode: SummaryModelModes.Custom)));

            // 22. CustomModel resolves selected Provider and Model independently from primary
            summaryAi.Update(SummaryModelModes.Custom, "https://summary-provider.example.com/v1", "sk-summary-secret", "deepseek-chat", null);
            var customResolved = summarizer.ResolveAiConfig(new ContextOptionsDto(SummaryModelMode: SummaryModelModes.Custom));
            Assert.Equal("https://summary-provider.example.com/v1", customResolved.Endpoint);
            Assert.Equal("sk-summary-secret", customResolved.ApiKey);
            Assert.Equal("deepseek-chat", customResolved.ModelId);

            // 24. Frontend budget cannot exceed backend model constraints
            var backendConstrainedAdapter = new ProviderAdapter("claude", true, InputTokenBudget: 32_000, MaxOutputTokens: 4_096);
            var (totalBudget, effectiveHistoryBudget, compressionThreshold, reservedOutput) =
                ConversationContextManager.ResolveBudgets(
                    backendConstrainedAdapter,
                    new ContextOptionsDto(EnableSummarization: true, MaxContextTokens: 500_000, CompressionThresholdTokens: 400_000),
                    systemAndToolOverheadTokens: 2_000);

            Assert.Equal(32_000, totalBudget);
            Assert.Equal(4_096, reservedOutput);
            Assert.Equal(32_000 - 2_000 - 4_096, effectiveHistoryBudget);
            Assert.True(compressionThreshold <= 32_000);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    // -------------------------------------------------------------------------
    // Test doubles
    // -------------------------------------------------------------------------

    private sealed class FakeSummaryChatClient(string summaryResponse) : IAiClientProvider, IChatClient
    {
        public int CallCount { get; private set; }
        public List<string> CapturedInputs { get; } = [];

        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("openai", false, null, null);
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            CapturedInputs.Add(string.Join("\n", messages.Select(m => m.Text ?? string.Empty)));
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, summaryResponse)));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            CapturedInputs.Add(string.Join("\n", messages.Select(m => m.Text ?? string.Empty)));
            yield return new ChatResponseUpdate(ChatRole.Assistant, summaryResponse);
        }
    }

    private sealed class FailingChatClient(Exception ex) : IAiClientProvider, IChatClient
    {
        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("openai", false, null, null);
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => Task.FromException<ChatResponse>(ex);

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw ex;
    }

    private sealed class SlowCancellingChatClient : IAiClientProvider, IChatClient
    {
        public IChatClient CreateClient(AiConfig config) => this;
        public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId) => new("openai", false, null, null);
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "late"));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "late");
        }
    }
}
