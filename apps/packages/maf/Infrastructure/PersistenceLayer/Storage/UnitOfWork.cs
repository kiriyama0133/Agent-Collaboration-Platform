using Maf.Application.Services;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 每次操作都在宿主那边即时提交，这里没有待提交的变更可刷。
/// 保留类型是为了让用例代码与仓储抽象保持原样。
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    public Task<int> SaveAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
