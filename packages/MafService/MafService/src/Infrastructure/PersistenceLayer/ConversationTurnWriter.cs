using System.Text.Json;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain;
using MafService.Domain.Conversations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MafService.Infrastructure.PersistenceLayer;

/// <summary>
/// 把一轮对话（user + assistant，含 trace 步骤）写进 Conversations / ConversationItems。
/// 落库失败只记日志：模型回复已经流给用户了，不该因为写库把整轮变成错误.
/// </summary>
public sealed class ConversationTurnWriter(
    IServiceScopeFactory scopeFactory,
    ILogger<ConversationTurnWriter> logger) : IConversationTurnWriter
{
    private const int TitleLength = 60;

    // 与 SignalR 线上格式保持一致：steps 里的 Kind/ToolName 等都要 camelCase，前端才能直接反序列化
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);

    public async Task PersistTurnAsync(ChatTurnRecord turn, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(turn);

        if (string.IsNullOrWhiteSpace(turn.UserText) && string.IsNullOrWhiteSpace(turn.AssistantText))
        {
            return;
        }

        try
        {
            using var scope = scopeFactory.CreateScope();
            var entityFactory = scope.ServiceProvider.GetRequiredService<IEntityFactory>();
            var conversationRepository = scope.ServiceProvider.GetRequiredService<IConversationRepository>();
            var itemRepository = scope.ServiceProvider.GetRequiredService<IConversationItemRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var conversation = await conversationRepository.GetAsync(turn.ConversationId, cancellationToken);
            if (conversation is null)
            {
                // 会话行缺失时按本轮的真实归属补建；猜成默认值会让 agent 会话在下一轮被降级成 chat 策略
                var agentId = string.IsNullOrWhiteSpace(turn.AgentId) ? ConversationAgents.Default : turn.AgentId.Trim();

                conversation = entityFactory.NewConversation(
                    BuildTitle(turn.UserText),
                    agentId,
                    turn.ModelId,
                    null,
                    null,
                    JsonSerializer.Serialize(new { endpoint = turn.Endpoint, agentId }, ContentOptions),
                    turn.ConversationId);

                await conversationRepository.AddAsync(conversation, cancellationToken);
            }
            else
            {
                conversation.SwitchModel(turn.ModelId);
                await conversationRepository.UpdateAsync(conversation, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(turn.UserText))
            {
                // 图片只留元信息：字节进库会让每条历史消息都背着几百 KB 的 base64
                object userPayload = turn.Attachments is { Count: > 0 }
                    ? new
                    {
                        type = "message",
                        role = "user",
                        text = turn.UserText,
                        attachments = turn.Attachments.Select(attachment => new
                        {
                            attachment.Name,
                            attachment.MediaType,
                            attachment.Size
                        })
                    }
                    : new { type = "message", role = "user", text = turn.UserText };

                var userItem = entityFactory.NewConversationItem(
                    conversation.Id,
                    conversation.NextSequence(),
                    "user",
                    JsonSerializer.Serialize(userPayload, ContentOptions));

                await itemRepository.AddAsync(userItem, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(turn.AssistantText) || turn.Steps is { Count: > 0 })
            {
                // 有 trace 就一并存：重开会话时步骤能原样回放
                object payload = turn.Steps is { Count: > 0 }
                    ? new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText, steps = turn.Steps }
                    : new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText };

                var assistantItem = entityFactory.NewConversationItem(
                    conversation.Id,
                    conversation.NextSequence(),
                    "assistant",
                    JsonSerializer.Serialize(payload, ContentOptions),
                    turn.Usage);

                await itemRepository.AddAsync(assistantItem, cancellationToken);
            }

            await unitOfWork.SaveAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to persist chat turn for conversation {ConversationId}", turn.ConversationId);
        }
    }

    private static string BuildTitle(string userText)
    {
        var normalized = string.Join(' ', userText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length == 0) return "Untitled";
        return normalized.Length <= TitleLength ? normalized : string.Concat(normalized.AsSpan(0, TitleLength), "...");
    }
}
