namespace Maf.Agent.Domain;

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

/// <summary>
/// 图片附件领域值对象：仅持有领域数据（名称、媒体类型、已解码字节与大小）和业务不变量（数量、大小、媒体类型白名单）。
/// Base64 / DataUrl 等传输层编解码属于基础设施层，严禁侵入领域层。
/// </summary>
public sealed record ChatAttachment(string Name, string MediaType, ReadOnlyMemory<byte> Content, long Size)
{
    public const int MaxPerMessage = 4;
    public const long MaxBytes = 4 * 1024 * 1024;

    public static bool IsSupportedMediaType(string? mediaType)
        => mediaType is "image/png" or "image/jpeg" or "image/webp";

    public bool IsSupportedImage => IsSupportedMediaType(MediaType);

    public static ChatAttachment Create(
        string? name,
        string? mediaType,
        ReadOnlyMemory<byte> content,
        long? declaredSize = null)
    {
        if (!IsSupportedMediaType(mediaType))
        {
            throw new InputValidationException("仅支持 png / jpeg / webp 图片附件");
        }

        var actualSize = content.Length;
        if (declaredSize is < 0 || declaredSize > MaxBytes || actualSize <= 0 || actualSize > MaxBytes)
        {
            throw new InputValidationException($"图片 {name} 无效或超出 {MaxBytes / (1024 * 1024)} MB 大小上限");
        }

        var cleanName = string.IsNullOrWhiteSpace(name) ? "image" : name.Trim();
        return new ChatAttachment(cleanName, mediaType!, content, declaredSize ?? actualSize);
    }

    public static IReadOnlyList<ChatAttachment> ValidateList(
        IReadOnlyList<ChatAttachment?>? items,
        string fieldName = "attachments")
    {
        if (items is null || items.Count == 0) return [];
        if (items.Count > MaxPerMessage)
        {
            throw new InputValidationException($"{fieldName} 单条消息最多允许 {MaxPerMessage} 张图片");
        }

        var accepted = new List<ChatAttachment>(items.Count);
        foreach (var item in items)
        {
            if (item is null)
            {
                throw new InputValidationException($"{fieldName} 包含空的图片附件");
            }

            accepted.Add(Create(item.Name, item.MediaType, item.Content, item.Size));
        }

        return accepted;
    }
}

/// <summary>Agent 工作区会话聚合根，严格按 ProjectId 归属隔离。</summary>
public sealed class AgentSession
{
    public Guid Id { get; }
    public string ProjectId { get; }
    public string Title { get; private set; }
    public string ModelId { get; private set; }
    public int LastSequence { get; private set; }
    public SessionStatus Status { get; private set; }
    public bool IsPinned { get; private set; }
    public DateTime CreatedAt { get; }
    public DateTime UpdatedAt { get; private set; }

    public AgentSession(
        Guid id,
        string projectId,
        string title,
        string modelId,
        int lastSequence,
        SessionStatus status,
        bool isPinned,
        DateTime createdAt,
        DateTime updatedAt)
    {
        Id = id;
        ProjectId = projectId;
        Title = title;
        ModelId = modelId;
        LastSequence = lastSequence;
        Status = status;
        IsPinned = isPinned;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public static AgentSession Create(string? projectId, string? title, string? modelId)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new InputValidationException("Agent 会话必须指定所属项目 ID (agentId)");
        }

        var now = DateTime.UtcNow;
        var cleanTitle = string.IsNullOrWhiteSpace(title) ? "Agent 工作区" : title.Trim();
        if (cleanTitle.Length > 200)
        {
            throw new InputValidationException("会话标题长度不能超过 200 字符");
        }

        var cleanModel = string.IsNullOrWhiteSpace(modelId) ? "default" : modelId.Trim();
        return new AgentSession(Guid.NewGuid(), projectId.Trim(), cleanTitle, cleanModel, 0, SessionStatus.Active, false, now, now);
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
