using System.Text.Json;
using Maf.Agent.Domain;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层图片附件编解码器：
/// 负责处理传输层/存储层的 Base64 DataUrl 预检、解码与重新编码，
/// 使领域值对象 <see cref="ChatAttachment"/> 彻底与传输编码格式解耦，并消除重复解码。
/// </summary>
public static class DataUrlAttachmentCodec
{
    private const int MaxDataUrlChars = (int)(ChatAttachment.MaxBytes * 4 / 3) + 1024;

    public static ChatAttachment Decode(
        string? name,
        string? mediaType,
        string? dataUrl,
        long declaredSize,
        string fieldName = "attachments")
    {
        if (!ChatAttachment.IsSupportedMediaType(mediaType) || string.IsNullOrWhiteSpace(dataUrl))
        {
            throw new InputValidationException($"{fieldName} 仅支持带 base64 DataUrl 的 png / jpeg / webp 图片");
        }

        if (declaredSize < 0 || declaredSize > ChatAttachment.MaxBytes || dataUrl.Length > MaxDataUrlChars)
        {
            throw new InputValidationException($"图片 {name} 超出 {ChatAttachment.MaxBytes / (1024 * 1024)} MB 大小上限");
        }

        var bytes = TryDecodeBase64(dataUrl);
        if (bytes is null || bytes.Length == 0 || bytes.Length > ChatAttachment.MaxBytes)
        {
            throw new InputValidationException($"图片 {name} base64 数据无效或超出 4 MB");
        }

        return ChatAttachment.Create(name, mediaType, bytes, declaredSize);
    }

    public static IReadOnlyList<ChatAttachment> DecodeList<T>(
        IReadOnlyList<T?>? items,
        Func<T, (string? Name, string? MediaType, string? DataUrl, long Size)> selector,
        string fieldName = "attachments")
        where T : class
    {
        if (items is null || items.Count == 0) return [];
        if (items.Count > ChatAttachment.MaxPerMessage)
        {
            throw new InputValidationException($"{fieldName} 单条消息最多允许 {ChatAttachment.MaxPerMessage} 张图片");
        }

        var decoded = new List<ChatAttachment>(items.Count);
        foreach (var item in items)
        {
            if (item is null)
            {
                throw new InputValidationException($"{fieldName} 仅支持带 base64 DataUrl 的 png / jpeg / webp 图片");
            }

            var (name, mediaType, dataUrl, size) = selector(item);
            decoded.Add(Decode(name, mediaType, dataUrl, size, fieldName));
        }

        return decoded;
    }

    public static ChatAttachment? TryDecode(string? name, string? mediaType, string? dataUrl, long declaredSize)
    {
        if (!ChatAttachment.IsSupportedMediaType(mediaType) || string.IsNullOrWhiteSpace(dataUrl)) return null;
        if (declaredSize < 0 || declaredSize > ChatAttachment.MaxBytes || dataUrl.Length > MaxDataUrlChars) return null;

        var bytes = TryDecodeBase64(dataUrl);
        if (bytes is null || bytes.Length == 0 || bytes.Length > ChatAttachment.MaxBytes) return null;

        var cleanName = string.IsNullOrWhiteSpace(name) ? "image" : name.Trim();
        return new ChatAttachment(cleanName, mediaType!, bytes, declaredSize > 0 ? declaredSize : bytes.Length);
    }

    public static string EncodeToDataUrl(ChatAttachment attachment)
        => $"data:{attachment.MediaType};base64,{Convert.ToBase64String(attachment.Content.Span)}";

    public static IReadOnlyList<ChatAttachment> ExtractFromContentJson(string contentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(contentJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("attachments", out var prop)
                || prop.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var list = new List<ChatAttachment>();
            foreach (var item in prop.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "image" : "image";
                var mediaType = item.TryGetProperty("mediaType", out var mt) && mt.ValueKind == JsonValueKind.String ? mt.GetString() ?? string.Empty : string.Empty;
                var dataUrl = item.TryGetProperty("dataUrl", out var du) && du.ValueKind == JsonValueKind.String ? du.GetString() ?? string.Empty : string.Empty;
                var size = item.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var parsedSize) ? parsedSize : 0L;

                var decoded = TryDecode(name, mediaType, dataUrl, size);
                if (decoded is not null)
                {
                    list.Add(decoded);
                    if (list.Count >= ChatAttachment.MaxPerMessage) break;
                }
            }

            return list;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static byte[]? TryDecodeBase64(string dataUrl)
    {
        var comma = dataUrl.IndexOf(',');
        if (comma <= 0) return null;

        try
        {
            return Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
