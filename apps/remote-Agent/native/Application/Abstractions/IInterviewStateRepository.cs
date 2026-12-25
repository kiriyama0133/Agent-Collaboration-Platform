namespace Maf.Agent.Application;

/// <summary>
/// Interview 模式面试状态持久化抽象：隔离业务与具体 SQLite / SessionStore 序列化实现。
/// </summary>
public interface IInterviewStateRepository
{
    Task<InterviewStateDto?> LoadAsync(Guid conversationId, CancellationToken cancellationToken);
    Task SaveAsync(Guid conversationId, InterviewStateDto state, CancellationToken cancellationToken);
}
