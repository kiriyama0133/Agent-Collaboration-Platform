using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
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
/// Chat 回合顶层编排器（仅负责生命周期协调，其余职责已按单一职责拆出）：
/// - 状态容器：<see cref="ChatTurnState"/>
/// - 消息组装：<see cref="ChatMessageFactory"/>
/// - 中间件管道：<see cref="ChatContextPreparationMiddleware"/> / <see cref="ChatStreamTelemetryMiddleware"/>
/// - 工具适配：<see cref="ChatToolAdapters"/>
/// - Agent 装配：<see cref="ChatAgentFactory"/>
/// - 落库与收尾通知：<see cref="ChatTurnPersister"/>
/// </summary>
public sealed class ChatTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    IConversationStore store,
    IEnumerable<IServerTool> serverTools,
    ILogger<ChatTurnRunner> logger,
    IMcpToolProvider? mcpTools = null)
{
    private readonly ChatAgentFactory _agentFactory = new(serverTools.ToList(), mcpTools, logger);
    private readonly ChatTurnPersister _persister = new(store, logger);

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedChatTurn turn,
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        int? requestedMaxContextTokens = null,
        IReadOnlyList<IClientChatTool>? clientTools = null)
    {
        var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        var producer = ProduceAsync(turn, requestedMaxContextTokens, clientTools ?? [], channel.Writer, cancellationToken);

        await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
        {
            yield return evt;
        }

        await producer;
    }

    private async Task ProduceAsync(
        PreparedChatTurn turn,
        int? requestedMaxContextTokens,
        IReadOnlyList<IClientChatTool> clientTools,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            var (rawClient, model, state) = InitializeTurn(requestedMaxContextTokens);
            var trimmed = ChatContextWindow.Trim(ChatMessageFactory.BuildMessages(turn.Messages), state.InputTokenBudget);

            await writer.WriteAsync(
                ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, state.InputTokenBudget, trimmed.DroppedMessages),
                cancellationToken);

            var agent = await _agentFactory.CreateAgentAsync(rawClient, clientTools, state, writer, cancellationToken);

            var stopwatch = Stopwatch.StartNew();
            await foreach (var update in agent.RunStreamingAsync(trimmed.Messages, cancellationToken: cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    state.AppendAnswer(update.Text);
                    await writer.WriteAsync(ChatStreamEvents.MessageDelta(update.Text), cancellationToken);
                }
            }
            stopwatch.Stop();

            if (!state.AbortedWithError)
            {
                await writer.WriteAsync(ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds), cancellationToken);
            }

            await _persister.PersistAndNotifyAsync(turn, model, state, writer, cancellationToken);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private (IChatClient RawClient, string Model, ChatTurnState State) InitializeTurn(int? requestedMaxContextTokens)
    {
        var config = aiSettings.Current;
        var rawClient = clientProvider.CreateClient(config);
        var adapter = clientProvider.ResolveAdapter(config.Endpoint, config.ModelId);
        var effectiveBudget = requestedMaxContextTokens is > 0
            ? requestedMaxContextTokens
            : adapter.InputTokenBudget is > 0
                ? adapter.InputTokenBudget
                : null;

        return (rawClient, config.ModelId, new ChatTurnState(adapter, effectiveBudget));
    }
}
