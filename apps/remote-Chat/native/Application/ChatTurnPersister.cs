using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Maf.Chat.Application;

/// <summary>
/// 负责将完成的 Chat 回合落入 SQLite 并向前端事件流发送收尾通知。
/// </summary>
internal sealed class ChatTurnPersister(IConversationStore store, ILogger logger)
{
    public async Task PersistAndNotifyAsync(
        PreparedChatTurn turn,
        string model,
        ChatTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
        var record = new ChatTurnPersistRecord(
            turn.ConversationId,
            model,
            question?.Text ?? string.Empty,
            state.GetAnswer(),
            state.SnapshotSteps(),
            state.GetTotalUsageOrNull(),
            question?.Attachments);

        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            await writer.WriteAsync(ChatStreamEvents.ConversationsChanged(), cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist chat turn for {ConversationId}", record.ConversationId);
            await writer.WriteAsync(
                ChatStreamEvents.Error("database_error", "回复已生成，但写入本地数据库失败"),
                cancellationToken);
        }
    }
}
