using System.Text.Json;
using MafService.Domain.Conversations;

namespace MafService.WebApi.Hubs;

// 会话消息：Text 是可直接 Markdown 渲染的正文，Steps 是该轮的 agent trace（历史会话可原样回放），
// Usage 是该轮模型用量（老数据没有）
public sealed record ConversationMessageDto(
    Guid Id,
    int Sequence,
    string Role,
    string Text,
    JsonElement? Steps,
    TokenUsage? Usage,
    DateTime CreatedAt);
