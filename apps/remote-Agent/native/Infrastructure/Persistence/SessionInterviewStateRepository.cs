using System.Text.Json;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 <see cref="ISessionStore"/> 的 <see cref="IInterviewStateRepository"/> 持久化实现（沿用现有 SQLite 表结构，零协议变更）。
/// </summary>
public sealed class SessionInterviewStateRepository(ISessionStore store) : IInterviewStateRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<InterviewStateDto?> LoadAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var raw = await store.GetInterviewStateJsonAsync(conversationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize<InterviewStateDto>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task SaveAsync(Guid conversationId, InterviewStateDto state, CancellationToken cancellationToken)
        => store.SaveInterviewStateJsonAsync(conversationId, JsonSerializer.Serialize(state, JsonOptions), cancellationToken);
}
