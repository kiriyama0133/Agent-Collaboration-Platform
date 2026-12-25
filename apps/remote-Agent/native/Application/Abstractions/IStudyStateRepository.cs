namespace Maf.Agent.Application;

/// <summary>
/// Study 模式学习状态持久化抽象：隔离业务与具体 SQLite / SessionStore 序列化实现。
/// </summary>
public interface IStudyStateRepository
{
    Task<StudyStateDto?> LoadAsync(Guid conversationId, CancellationToken cancellationToken);
    Task SaveAsync(Guid conversationId, StudyStateDto state, CancellationToken cancellationToken);
}
