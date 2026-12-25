using System.Text.Json;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 <see cref="ISessionStore"/> 的 <see cref="IStudyStateRepository"/> 持久化实现（沿用现有 SQLite 表结构，零协议变更）。
/// </summary>
public sealed class SessionStudyStateRepository(ISessionStore store) : IStudyStateRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<StudyStateDto?> LoadAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var raw = await store.GetStudyStateJsonAsync(conversationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize<StudyStateDto>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task SaveAsync(Guid conversationId, StudyStateDto state, CancellationToken cancellationToken)
        => store.SaveStudyStateJsonAsync(conversationId, JsonSerializer.Serialize(state, JsonOptions), cancellationToken);
}
