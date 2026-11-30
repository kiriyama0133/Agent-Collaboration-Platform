using MafService.Application.Boundaries.Conversations;
using MafService.Domain.Conversations;

namespace MafService.Application.Repositories;

// 一轮对话的落库输入：用户提问 + 最终回答 + trace 步骤 + 整轮 token 用量
public sealed record ChatTurnRecord(
    Guid ConversationId,
    string ModelId,
    string? Endpoint,
    string Source,
    string UserText,
    string AssistantText,
    IReadOnlyList<ChatTraceStep>? Steps,
    TokenUsage? Usage);

public interface IConversationTurnWriter
{
    Task PersistTurnAsync(ChatTurnRecord turn, CancellationToken cancellationToken = default);
}
