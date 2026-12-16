using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Maf.Chat.Domain;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Chat.Application;

public interface IServerTool
{
    AITool Definition { get; }
    bool IsAvailable { get; }
}

public interface IAiClientProvider
{
    IChatClient CreateClient(AiConfig config);
    ProviderAdapter ResolveAdapter(string? endpoint, string? modelId);
}

/// <summary>
/// 基于 Microsoft Agent Framework (<see cref="ChatClientAgent"/>) 的 Chat 回合执行器。
/// 底层手写循环对照实现保留在 <see cref="Classic.ClassicChatTurnRunner"/> 中（未启用，仅供学习）。
/// </summary>
public sealed class ChatTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    IConversationStore store,
    IEnumerable<IServerTool> serverTools,
    ILogger<ChatTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    private const int MaxChatRounds = 12;
    private const int MaxToolResultChars = 16_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<IServerTool> _tools = serverTools.ToList();

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedChatTurn turn,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int? requestedMaxContextTokens = null)
    {
        var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        var producer = ProduceAsync(turn, requestedMaxContextTokens, channel.Writer, cancellationToken);

        await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return evt;
        }

        await producer;
    }

    private async Task ProduceAsync(
        PreparedChatTurn turn,
        int? requestedMaxContextTokens,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var config = aiSettings.Current;
            var rawClient = clientProvider.CreateClient(config);
            var model = config.ModelId;
            var adapter = clientProvider.ResolveAdapter(config.Endpoint, model);
            var effectiveBudget = requestedMaxContextTokens is > 0
                ? requestedMaxContextTokens
                : adapter.InputTokenBudget is > 0
                    ? adapter.InputTokenBudget
                    : null;
            var state = new TurnExecutionState(adapter, effectiveBudget);

            var trimmed = ChatContextWindow.Trim(BuildMessages(turn.Messages), effectiveBudget);
            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, effectiveBudget, trimmed.DroppedMessages),
                cancellationToken);

            var mcpFunctions = mcpTools is not null
                ? await mcpTools.ResolveToolsAsync(cancellationToken)
                : [];
            var wrappedTools = _tools
                .Where(t => t.IsAvailable)
                .Select(t => t.Definition)
                .OfType<AIFunction>()
                .Concat(mcpFunctions)
                .Select(fn => (AITool)new TracingServerAIFunction(fn, writer, state, logger))
                .ToList();

            var adapterClient = new TracingStreamChatClient(rawClient, state, writer);
            var invokingClient = new ChatClientBuilder(adapterClient)
                .UseFunctionInvocation(loggerFactory: null, configure: fic =>
                {
                    fic.MaximumIterationsPerRequest = MaxChatRounds;
                    fic.AllowConcurrentInvocation = true;
                })
                .Build();

            var agent = new ChatClientAgent(
                invokingClient,
                new ChatClientAgentOptions
                {
                    Name = "MafChatAgent",
                    Description = "Microsoft Agent Framework conversational assistant",
                    UseProvidedChatClientAsIs = true,
                    ChatOptions = new ChatOptions
                    {
                        MaxOutputTokens = adapter.MaxOutputTokens,
                        AllowMultipleToolCalls = true,
                        Tools = wrappedTools.Count > 0 ? wrappedTools : null
                    }
                });

            var stopwatch = Stopwatch.StartNew();
            await foreach (var update in agent.RunStreamingAsync(trimmed.Messages, cancellationToken: cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    state.Answer.Append(update.Text);
                    await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
                }
            }

            stopwatch.Stop();
            if (!state.AbortedWithError)
            {
                await writer.WriteAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
            var persistError = await TryPersistAsync(new ChatTurnPersistRecord(
                turn.ConversationId,
                model,
                question?.Text ?? string.Empty,
                state.Answer.ToString(),
                state.SnapshotSteps(),
                state.TotalUsage.IsEmpty ? null : state.TotalUsage,
                question?.Attachments), cancellationToken);

            if (persistError is not null)
            {
                await writer.WriteAsync(ChatStreamEvents.Error("database_error", persistError), cancellationToken);
            }
            else
            {
                await writer.WriteAsync(ChatStreamEvents.ConversationsChanged(), cancellationToken);
            }
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private async Task<string?> TryPersistAsync(ChatTurnPersistRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist chat turn for {ConversationId}", record.ConversationId);
            return "回复已生成，但写入本地数据库失败";
        }
    }

    internal static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    internal static List<ChatMessage> BuildMessages(IReadOnlyList<ChatTurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    private static List<AIContent> BuildContents(ChatTurnMessage message)
    {
        var contents = new List<AIContent>(1 + (message.Attachments?.Count ?? 0));
        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            contents.Add(new TextContent(message.Text));
        }

        if (message.Attachments is { Count: > 0 })
        {
            foreach (var attachment in message.Attachments)
            {
                if (attachment.TryDecode() is { Length: > 0 } bytes)
                {
                    contents.Add(new DataContent(bytes, attachment.MediaType));
                }
            }
        }

        if (contents.Count == 0)
        {
            contents.Add(new TextContent(string.Empty));
        }

        return contents;
    }

    internal sealed class TurnExecutionState(
        ProviderAdapter adapter,
        int? inputTokenBudget)
    {
        private readonly Lock _stepsGate = new();
        private readonly List<ChatTraceStep> _steps = [];

        public ProviderAdapter Adapter { get; } = adapter;
        public int? InputTokenBudget { get; } = inputTokenBudget;
        public int Round { get; set; }
        public bool AbortedWithError { get; set; }
        public StringBuilder Answer { get; } = new();
        public TokenUsage TotalUsage { get; set; } = TokenUsage.Zero;

        public void AddStep(ChatTraceStep step)
        {
            lock (_stepsGate) _steps.Add(step);
        }

        public IReadOnlyList<ChatTraceStep> SnapshotSteps()
        {
            lock (_stepsGate) return [.. _steps];
        }
    }

    private sealed class TracingServerAIFunction(
        AIFunction inner,
        ChannelWriter<ChatStreamEvent> writer,
        TurnExecutionState state,
        ILogger logger) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var callId = FunctionInvokingChatClient.CurrentContext?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var raw = await base.InvokeCoreAsync(arguments, cancellationToken);
                var text = raw switch
                {
                    null => string.Empty,
                    string str => str,
                    JsonElement { ValueKind: JsonValueKind.String } jsonStr => jsonStr.GetString() ?? string.Empty,
                    _ => JsonSerializer.Serialize(raw, WireOptions)
                };
                var clipped = Clip(text);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, false), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, false));
                return clipped;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Server tool {ToolName} failed", Name);
                var clipped = Clip(ex.Message);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, true));
                return clipped;
            }
        }
    }

    private sealed class TracingStreamChatClient(
        IChatClient innerClient,
        TurnExecutionState state,
        ChannelWriter<ChatStreamEvent> writer) : DelegatingChatClient(innerClient)
    {
        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var round = state.Round++;
            var trimmed = ChatContextWindow.Trim(messages.ToList(), state.InputTokenBudget).Messages;
            if (state.InputTokenBudget is > 0)
            {
                var estimated = TokenEstimator.Estimate(trimmed);
                if (estimated > state.InputTokenBudget.Value)
                {
                    state.AbortedWithError = true;
                    await writer.WriteAsync(
                        ChatStreamEvents.Error("context_budget_exceeded", $"本轮上下文约 {estimated} token，超出你设置的 {state.InputTokenBudget.Value} 预算上限"),
                        cancellationToken);
                    yield break;
                }
            }

            var thought = new StringBuilder();
            var thoughtStarted = false;
            TokenUsage? roundUsage = null;

            await foreach (var update in InnerClient.GetStreamingResponseAsync(trimmed, options, cancellationToken))
            {
                foreach (var part in update.Contents)
                {
                    if (part is TextReasoningContent reasoningPart && !string.IsNullOrEmpty(reasoningPart.Text))
                    {
                        thought.Append(reasoningPart.Text);
                        await writer.WriteAsync(
                            thoughtStarted
                                ? ChatStreamEvents.ThoughtDelta(reasoningPart.Text)
                                : ChatStreamEvents.ThoughtStart(reasoningPart.Text),
                            cancellationToken);
                        thoughtStarted = true;
                    }
                    else if (part is UsageContent { Details: { } details })
                    {
                        roundUsage = new TokenUsage(
                            (int)(details.InputTokenCount ?? 0),
                            (int)(details.OutputTokenCount ?? 0),
                            (int)(details.CachedInputTokenCount ?? 0),
                            (int)(details.ReasoningTokenCount ?? 0));
                    }
                }

                yield return update;
            }

            if (thought.Length > 0)
            {
                state.AddStep(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
            }

            if (roundUsage is not null)
            {
                state.TotalUsage = state.TotalUsage.Add(roundUsage);
                await writer.WriteAsync(ChatStreamEvents.Usage(round, roundUsage), cancellationToken);
            }
        }
    }
}
