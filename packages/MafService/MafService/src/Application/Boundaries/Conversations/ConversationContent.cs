using System.Text.Json;

namespace MafService.Application.Boundaries.Conversations;

// ConversationItems.ContentJson 里存的是 {type, role, text, ...}，这里只取纯文本
public static class ConversationContent
{
    public static string ExtractText(string contentJson)
    {
        try
        {
            using var document = JsonDocument.Parse(contentJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("text", out var text)
                && text.ValueKind == JsonValueKind.String)
            {
                return text.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
            // 历史数据可能不是 JSON，原样返回
        }

        return contentJson;
    }

    // ContentJson 里可选的 steps 数组，形状与 ChatTraceStep 一致；没有就返回 null
    public static JsonElement? ExtractSteps(string contentJson)
    {
        try
        {
            using var document = JsonDocument.Parse(contentJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("steps", out var steps)
                && steps.ValueKind == JsonValueKind.Array)
            {
                return steps.Clone();
            }
        }
        catch (JsonException)
        {
            // 历史数据可能不是 JSON，当作没有 trace
        }

        return null;
    }
}
