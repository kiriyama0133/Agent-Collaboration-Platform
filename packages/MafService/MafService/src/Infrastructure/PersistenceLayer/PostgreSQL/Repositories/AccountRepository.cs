using MafService.Application.Repositories;
using MafService.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;

public sealed class AccountRepository(GenocsContext context) : IAccountRepository
{
    private readonly GenocsContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task AddAsync(IAccount account, ICredit credit, CancellationToken cancellationToken = default)
    {
        await _context.Accounts.AddAsync((Account)account, cancellationToken);
        await _context.Credits.AddAsync((Credit)credit, cancellationToken);
    }

    public async Task DeleteAsync(IAccount account, CancellationToken cancellationToken = default)
    {
        const string deleteSQL =
            @"DELETE FROM ""Credit"" WHERE ""AccountId"" = @Id;
              DELETE FROM ""Debit"" WHERE ""AccountId"" = @Id;
              DELETE FROM ""Account"" WHERE ""Id"" = @Id;";

        NpgsqlParameter id = new("@Id", account.Id);
        _ = await _context.Database.ExecuteSqlRawAsync(deleteSQL, [id], cancellationToken);
    }

    public async Task<IAccount?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var account = await _context
            .Accounts
            .Where(a => a.Id == id)
            .SingleOrDefaultAsync(cancellationToken);

        if (account == null)
        {
            return null;
        }

        List<Credit> credits = await _context.Credits
            .Where(e => e.AccountId == id)
            .ToListAsync(cancellationToken);

        List<Debit> debits = await _context.Debits
            .Where(e => e.AccountId == id)
            .ToListAsync(cancellationToken);

        account.Load(credits, debits);

        return account;
    }

    public async Task UpdateAsync(IAccount account, ICredit credit, CancellationToken cancellationToken = default)
        => await _context.Credits.AddAsync((Credit)credit, cancellationToken);

    public async Task UpdateAsync(IAccount account, IDebit debit, CancellationToken cancellationToken = default)
        => await _context.Debits.AddAsync((Debit)debit, cancellationToken);
}
