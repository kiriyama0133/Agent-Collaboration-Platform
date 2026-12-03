using MafService.Application.Exceptions;

namespace MafService.Application.Boundaries.Conversations;

/// <summary>
/// 一条消息或一次工具结果携带的图片。`DataUrl` 形如 `data:image/png;base64,...`，
/// 只在内存里活到这一轮结束——落库只记名字、类型和大小，字节不进 Conversations 表。
/// <para>`Size` 是客户端给的展示值，校验时按 <see cref="DataUrl"/> 长度算，不要相信它。</para>
/// </summary>
public sealed record ChatAttachment(string Name, string MediaType, string DataUrl, long Size)
{
    public const int MaxPerMessage = 4;

    /// <summary>单张原图上限。base64 会膨胀约 1/3，这里按字节数判，不按字符串长度</summary>
    public const long MaxBytes = 4 * 1024 * 1024;

    // 只收这三种：端点对 image/svg+xml 之类会直接把整轮打回 400
    public bool IsSupportedImage => MediaType is "image/png" or "image/jpeg" or "image/webp";

    /// <summary>解码成字节；格式不对返回 null——丢掉这一张，不要把整轮变成故障</summary>
    public byte[]? TryDecode()
    {
        if (!IsSupportedImage || DataUrl.Length == 0) return null;

        var comma = DataUrl.IndexOf(',');
        if (comma <= 0) return null;

        try
        {
            return Convert.FromBase64String(DataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>入口处的统一收口：数量和大小超限时报错，而不是悄悄少发一张让模型答错题</summary>
public static class ChatAttachments
{
    // base64 是 4/3 膨胀，留一点余量给 data URL 前缀
    private const int MaxDataUrlChars = (int)(ChatAttachment.MaxBytes * 4 / 3) + 1024;

    public static IReadOnlyList<ChatAttachment> Accept(IReadOnlyList<ChatAttachment>? attachments, string parameterName)
    {
        if (attachments is null || attachments.Count == 0)
        {
            return [];
        }

        if (attachments.Count > ChatAttachment.MaxPerMessage)
        {
            throw new InputValidationException(
                $"{parameterName} accepts at most {ChatAttachment.MaxPerMessage} images per message.");
        }

        var accepted = new List<ChatAttachment>(attachments.Count);

        foreach (var attachment in attachments)
        {
            if (!attachment.IsSupportedImage || attachment.DataUrl.Length == 0)
            {
                throw new InputValidationException(
                    $"{parameterName} only accepts png / jpeg / webp images with a base64 data URL.");
            }

            // Size 是客户端给的展示值，不可信：真正的闸按 base64 长度算（*4/3 才是原始字节）
            if (attachment.DataUrl.Length > MaxDataUrlChars || attachment.Size > ChatAttachment.MaxBytes)
            {
                throw new InputValidationException(
                    $"{parameterName} image {attachment.Name} is larger than {ChatAttachment.MaxBytes / (1024 * 1024)} MB.");
            }

            accepted.Add(attachment);
        }

        return accepted;
    }
}
