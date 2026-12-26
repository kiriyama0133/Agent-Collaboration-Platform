#pragma warning disable MAAI001
using Maf.Agent.Application;
using Maf.Agent.Application.Services;
using Maf.Agent.Domain;
using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层 AI SDK 消息与多模态 <see cref="DataContent"/> 组装器。
/// </summary>
internal static class AgentMessageFactory
{
    public static List<ChatMessage> BuildMessages(IReadOnlyList<TurnMessage> messages)
        => messages.Select(BuildMessage).ToList();

    public static ChatMessage BuildMessage(TurnMessage message)
    {
        var role = string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)
            ? ChatRole.Assistant
            : string.Equals(message.Role, "system", StringComparison.OrdinalIgnoreCase)
                ? ChatRole.System
                : ChatRole.User;

        var chatMessage = new ChatMessage(role, BuildContents(message));
        if (message.IsSummary)
        {
            chatMessage.AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [CompactionMessageGroup.SummaryPropertyKey] = true
            };
        }

        return chatMessage;
    }

    public static ChatMessage BuildSyntheticToolImageMessage(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var images = new List<DataContent>(attachments.Count);
        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (!attachment.Content.IsEmpty && attachment.IsSupportedImage)
            {
                images.Add(new DataContent(attachment.Content, attachment.MediaType));
            }
        }

        return BuildSyntheticDataImagesMessage(toolName, images);
    }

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

    public static string StripLeakedToolMarkup(string? text)
        => ToolMarkupSanitizer.StripLeakedToolMarkup(text);

    public static string StripLeakedToolMarkupChunk(string? chunk)
        => ToolMarkupSanitizer.StripLeakedToolMarkupChunk(chunk);

    private static List<AIContent> BuildContents(TurnMessage message)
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
                if (!attachment.Content.IsEmpty && attachment.IsSupportedImage)
                {
                    contents.Add(new DataContent(attachment.Content, attachment.MediaType));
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
