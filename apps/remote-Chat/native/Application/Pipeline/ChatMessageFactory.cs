using Maf.Chat.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Application;

/// <summary>
/// 无状态的 Chat 消息与多模态 <see cref="DataContent"/> 组装辅助器。
/// </summary>
internal static class ChatMessageFactory
{
    public static List<ChatMessage> BuildMessages(IReadOnlyList<ChatTurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    public static ChatMessage BuildSyntheticDataImagesMessage(string toolName, IReadOnlyList<DataContent> images)
    {
        var contents = new List<AIContent>(images.Count + 1)
        {
            new TextContent($"{toolName} 返回的图片：")
        };

        foreach (var image in images.Take(ChatAttachment.MaxPerMessage))
        {
            contents.Add(image);
        }

        return new ChatMessage(ChatRole.User, contents)
        {
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [ContextMetadataKeys.SyntheticImageFlag] = true
            }
        };
    }

    private static List<AIContent> BuildContents(ChatTurnMessage message)
    {
        var contents = new List<AIContent>(1 + (message.Attachments?.Count ?? 0));
        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            contents.Add(new TextContent(message.Text));
        }

        if (message.Attachments is { Count: > 0 })
        {
            foreach (var attachment in message.Attachments)
            {
                if (attachment.TryDecode() is { Length: > 0 } bytes)
                {
                    contents.Add(new DataContent(bytes, attachment.MediaType));
                }
            }
        }

        if (contents.Count == 0)
        {
            contents.Add(new TextContent(string.Empty));
        }

        return contents;
    }
}
