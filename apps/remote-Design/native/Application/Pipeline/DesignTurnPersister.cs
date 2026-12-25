using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Application;

/// <summary>
/// 负责将完成的画布回合落入 SQLite 并向前端事件流发送收尾通知。
/// </summary>
internal sealed class DesignTurnPersister(ISessionStore store, ILogger logger)
{
    public async Task PersistAndNotifyAsync(
        PreparedDesignTurn turn,
        string model,
        DesignTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
        var record = new DesignTurnPersistRecord(
            turn.ConversationId,
            turn.CanvasId,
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
            logger.LogError(ex, "Failed to persist design turn for {ConversationId}", record.ConversationId);
            await writer.WriteAsync(
                ChatStreamEvents.Error("database_error", "回复已生成，但写入本地数据库失败"),
                cancellationToken);
        }
    }
}
