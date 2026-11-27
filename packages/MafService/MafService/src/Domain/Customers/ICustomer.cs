using MafService.Domain.Accounts;
using Genocs.Common.Domain.Entities;

namespace MafService.Domain.Customers;

public interface ICustomer : IAggregateRoot<Guid>
{
    AccountCollection Accounts { get; }
    void Register(IAccount account);
}