using System.Text.RegularExpressions;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// 无状态的消息与多模态 <see cref="DataContent"/> 组装辅助器。
/// </summary>
internal static class AgentMessageFactory
{
    public static List<ChatMessage> BuildMessages(IReadOnlyList<TurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    public static ChatMessage BuildSyntheticToolImageMessage(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var images = new List<DataContent>(attachments.Count);
        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (attachment.TryDecode() is { Length: > 0 } bytes)
            {
                images.Add(new DataContent(bytes, attachment.MediaType));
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

    private static readonly Regex DsmlBlockRegex = new(
        @"<[\s｜|]*DSML[\s｜|]*(?:function_)?calls\b[^>]*>[\s\S]*?</[\s｜|]*DSML[\s｜|]*(?:function_)?calls\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DsmlTrailingRegex = new(
        @"<[\s｜|]*DSML[\s｜|]*[\s\S]*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DsmlTagRegex = new(
        @"</?[\s｜|]*DSML[\s｜|]*[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>剥离部分模型（如 DeepSeek）在工具轮次耗尽或回退时泄漏到正文的原始 DSML 工具调用标记（用于整段文本）。</summary>
    public static string StripLeakedToolMarkup(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var cleaned = DsmlBlockRegex.Replace(text, string.Empty);
        cleaned = DsmlTrailingRegex.Replace(cleaned, string.Empty);
        cleaned = DsmlTagRegex.Replace(cleaned, string.Empty);
        return cleaned.Trim();
    }

    /// <summary>
    /// 流式分片专用 DSML 清洗：严禁 Trim 或丢弃纯空白/换行分片（否则会吃掉 Markdown 标题空格、换行与代码块围栏）。
    /// </summary>
    public static string StripLeakedToolMarkupChunk(string? chunk)
    {
        if (string.IsNullOrEmpty(chunk)) return string.Empty;
        if (!chunk.Contains("DSML", StringComparison.OrdinalIgnoreCase)) return chunk;
        var cleaned = DsmlBlockRegex.Replace(chunk, string.Empty);
        cleaned = DsmlTrailingRegex.Replace(cleaned, string.Empty);
        cleaned = DsmlTagRegex.Replace(cleaned, string.Empty);
        return cleaned;
    }
}
