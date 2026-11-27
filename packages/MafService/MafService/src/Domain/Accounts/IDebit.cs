using MafService.Domain.ValueObjects;
using Genocs.Common.Domain.Entities;

namespace MafService.Domain.Accounts;

public interface IDebit : IEntity<Guid>
{
    PositiveMoney Sum(PositiveMoney amount);
}