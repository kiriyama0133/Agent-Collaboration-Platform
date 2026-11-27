using MafService.Domain.ValueObjects;
using Genocs.Common.Domain.Entities;

namespace MafService.Domain.Accounts;

public interface ICredit : IEntity<Guid>
{
    PositiveMoney Sum(PositiveMoney amount);
}