using System.Threading.Channels;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application;

/// <summary>
/// 负责将完成的 Agent 回合落入 SQLite 并向前端事件流发送收尾通知。
/// </summary>
internal sealed class AgentTurnPersister(ISessionStore store, ILogger logger)
{
    public async Task PersistAndNotifyAsync(
        PreparedAgentTurn turn,
        string model,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
        var record = new AgentTurnPersistRecord(
            turn.ConversationId,
            turn.ProjectId,
            model,
            question?.Text ?? string.Empty,
            ToolMarkupSanitizer.StripLeakedToolMarkup(state.GetAnswer()),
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
            logger.LogError(ex, "Failed to persist agent turn for {ConversationId}", record.ConversationId);
            await writer.WriteAsync(
                ChatStreamEvents.Error("database_error", "回复已生成，但写入本地数据库失败"),
                cancellationToken);
        }
    }
}
