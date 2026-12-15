namespace Maf.Design.Domain;

public enum SessionStatus
{
    Active = 0,
    Archived = 1,
    Deleted = 2
}

public sealed record TokenUsage(int InputTokens, int OutputTokens, int CachedInputTokens = 0, int ReasoningTokens = 0)
{
    public static readonly TokenUsage Zero = new(0, 0, 0, 0);

    public bool IsEmpty => InputTokens == 0 && OutputTokens == 0 && CachedInputTokens == 0 && ReasoningTokens == 0;

    public TokenUsage Add(TokenUsage other) => new(
        InputTokens + other.InputTokens,
        OutputTokens + other.OutputTokens,
        CachedInputTokens + other.CachedInputTokens,
        ReasoningTokens + other.ReasoningTokens);
}

public sealed record ChatAttachment(string Name, string MediaType, string DataUrl, long Size)
{
    public const int MaxPerMessage = 4;
    public const long MaxBytes = 4 * 1024 * 1024;
    private const int MaxDataUrlChars = (int)(MaxBytes * 4 / 3) + 1024;

    public bool IsSupportedImage => MediaType is "image/png" or "image/jpeg" or "image/webp";

    public byte[]? TryDecode()
    {
        if (!IsSupportedImage || string.IsNullOrEmpty(DataUrl)) return null;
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

    public static IReadOnlyList<ChatAttachment> ValidateList(IReadOnlyList<ChatAttachment?>? items, string fieldName = "attachments")
    {
        if (items is null || items.Count == 0) return [];
        if (items.Count > MaxPerMessage)
        {
            throw new InputValidationException($"{fieldName} 单条消息最多允许 {MaxPerMessage} 张图片");
        }

        var accepted = new List<ChatAttachment>(items.Count);
        foreach (var item in items)
        {
            if (item is null || !item.IsSupportedImage || string.IsNullOrWhiteSpace(item.DataUrl))
            {
                throw new InputValidationException($"{fieldName} 仅支持带 base64 DataUrl 的 png / jpeg / webp 图片");
            }

            if (item.Size < 0 || item.Size > MaxBytes || item.DataUrl.Length > MaxDataUrlChars)
            {
                throw new InputValidationException($"图片 {item.Name} 超出 {MaxBytes / (1024 * 1024)} MB 大小上限");
            }

            var decoded = item.TryDecode();
            if (decoded is null || decoded.Length == 0 || decoded.Length > MaxBytes)
            {
                throw new InputValidationException($"图片 {item.Name} base64 数据无效或超出 4 MB");
            }

            accepted.Add(item);
        }

        return accepted;
    }
}

/// <summary>OpenPencil 画布设计会话聚合根，按 CanvasId（如 openpencil:&lt;id&gt;）归属隔离。</summary>
public sealed class DesignSession
{
    public Guid Id { get; }
    public string CanvasId { get; }
    public string Title { get; private set; }
    public string ModelId { get; private set; }
    public int LastSequence { get; private set; }
    public SessionStatus Status { get; private set; }
    public bool IsPinned { get; private set; }
    public DateTime CreatedAt { get; }
    public DateTime UpdatedAt { get; private set; }

    public DesignSession(
        Guid id,
        string canvasId,
        string title,
        string modelId,
        int lastSequence,
        SessionStatus status,
        bool isPinned,
        DateTime createdAt,
        DateTime updatedAt)
    {
        Id = id;
        CanvasId = canvasId;
        Title = title;
        ModelId = modelId;
        LastSequence = lastSequence;
        Status = status;
        IsPinned = isPinned;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public static DesignSession Create(string? canvasId, string? title, string? modelId)
    {
        if (string.IsNullOrWhiteSpace(canvasId))
        {
            throw new InputValidationException("OpenPencil 会话必须指定所属画布 ID (agentId)");
        }

        var now = DateTime.UtcNow;
        var cleanTitle = string.IsNullOrWhiteSpace(title) ? "OpenPencil 画布" : title.Trim();
        if (cleanTitle.Length > 200)
        {
            throw new InputValidationException("会话标题长度不能超过 200 字符");
        }

        var cleanModel = string.IsNullOrWhiteSpace(modelId) ? "default" : modelId.Trim();
        return new DesignSession(Guid.NewGuid(), canvasId.Trim(), cleanTitle, cleanModel, 0, SessionStatus.Active, false, now, now);
    }

    public void Rename(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InputValidationException("会话标题不能为空");
        }

        var trimmed = title.Trim();
        if (trimmed.Length > 200)
        {
            throw new InputValidationException("会话标题长度不能超过 200 字符");
        }

        Title = trimmed;
    }

    public void SetPinned(bool pinned) => IsPinned = pinned;

    public void SoftDelete()
    {
        Status = SessionStatus.Deleted;
        UpdatedAt = DateTime.UtcNow;
    }
}
