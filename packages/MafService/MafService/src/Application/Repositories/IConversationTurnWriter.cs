using MafService.Application.Boundaries.Conversations;
using MafService.Domain.Conversations;

namespace MafService.Application.Repositories;

// 一轮对话的落库输入：归属 + 用户提问 + 最终回答 + trace 步骤 + 整轮 token 用量
// Attachments 只落元信息：图片字节进库会让每条历史消息都背着几百 KB 的 base64
public sealed record ChatTurnRecord(
    Guid ConversationId,
    string AgentId,
    string ModelId,
    string? Endpoint,
    string UserText,
    string AssistantText,
    IReadOnlyList<ChatTraceStep>? Steps,
    TokenUsage? Usage,
    IReadOnlyList<ChatAttachment>? Attachments = null);

public interface IConversationTurnWriter
{
    Task PersistTurnAsync(ChatTurnRecord turn, CancellationToken cancellationToken = default);
}
