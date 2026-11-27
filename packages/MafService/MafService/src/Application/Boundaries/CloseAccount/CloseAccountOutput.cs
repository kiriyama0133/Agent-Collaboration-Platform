using MafService.Application.Interfaces;
using MafService.Domain.Accounts;

namespace MafService.Application.Boundaries.CloseAccount;

public sealed class CloseAccountOutput(IAccount account) : IOutputType
{
    public Guid AccountId { get; } = account.Id;
}