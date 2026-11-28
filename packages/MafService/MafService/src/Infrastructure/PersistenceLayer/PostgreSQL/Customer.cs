using MafService.Domain.Customers;
using MafService.Domain.ValueObjects;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public class Customer : Domain.Customers.Customer
{
    protected Customer()
    {
    }

    public Customer(SSN ssn, Name name)
    {
        Id = Guid.NewGuid();
        SSN = ssn;
        Name = name;
    }

    public void LoadAccounts(IEnumerable<Guid> accounts)
    {
        Accounts = new AccountCollection();
        Accounts.Add(accounts);
    }
}
