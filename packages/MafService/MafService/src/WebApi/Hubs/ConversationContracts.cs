namespace MafService.WebApi.Hubs;

// 会话消息（已从 ConversationItems.ContentJson 解析出纯文本），供前端直接渲染
public sealed record ConversationMessageDto(
    Guid Id,
    int Sequence,
    string Role,
    string Text,
    DateTime CreatedAt);
