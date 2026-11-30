namespace MafService.WebApi.Hubs;

// 会话消息：Text 是可直接 Markdown 渲染的正文，Steps 是该轮的 agent trace（历史会话可原样回放）
public sealed record ConversationMessageDto(
    Guid Id,
    int Sequence,
    string Role,
    string Text,
    System.Text.Json.JsonElement? Steps,
    DateTime CreatedAt);
