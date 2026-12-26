namespace Maf.Agent.Application;

/// <summary>乐观并发冲突异常：当摘要版本已过期或被并发写入覆盖时抛出。</summary>
public sealed class ConcurrencyConflictException(string message) : Exception(message);

/// <summary>会话级持久摘要仓储抽象（Application 层所有，隔离 SQLite 实现）。</summary>
public interface IConversationSummaryRepository
{
    Task<ConversationSummaryDto?> LoadAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// 原子写入或更新会话摘要。
    /// <paramref name="expectedVersion"/> 为 0 表示首次创建；大于 0 表示期望更新的当前版本号。
    /// 若版本不匹配或覆盖序号倒退，必须抛出 <see cref="ConcurrencyConflictException"/>。
    /// </summary>
    Task<ConversationSummaryDto> SaveAsync(
        ConversationSummaryDto summary,
        int expectedVersion,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid sessionId,
        CancellationToken cancellationToken);
}
