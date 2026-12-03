using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

// 发给模型的一轮上下文（已从 ContentJson 解析出纯文本；本轮提问可能还带着图片）
public sealed record ChatTurnMessage(string Role, string Text, IReadOnlyList<ChatAttachment>? Attachments = null);

// 本轮流式回复的输入上下文：会话 + 模型 + 完整消息序列（含本轮用户提问）
public sealed class StartChatTurnOutput(
    Guid conversationId,
    string title,
    string agentId,
    string modelId,
    IReadOnlyList<ChatTurnMessage> messages) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
    public string Title { get; } = title;

    /// <summary>会话归属，前端工具按它过滤：不属于这里的前端工具一律不进本轮</summary>
    public string AgentId { get; } = agentId;

    public string ModelId { get; } = modelId;
    public IReadOnlyList<ChatTurnMessage> Messages { get; } = messages ?? throw new ArgumentNullException(nameof(messages));
}
