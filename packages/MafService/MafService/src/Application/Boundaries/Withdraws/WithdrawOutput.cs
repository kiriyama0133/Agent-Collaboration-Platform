using MafService.Application.Interfaces;
using MafService.Domain.Accounts;
using MafService.Domain.ValueObjects;

namespace MafService.Application.Boundaries.Withdraws;

public sealed class WithdrawOutput : IOutputType
{
    public Transaction Transaction { get; }
    public decimal UpdatedBalance { get; }

    public WithdrawOutput(IDebit debit, Money updatedBalance)
    {
        Debit debitEntity = (Debit)debit;

        Transaction = new Transaction(
            Debit.Description,
            debitEntity.Amount
            .ToMoney()
            .ToDecimal(),
            debitEntity.TransactionDate);

        UpdatedBalance = updatedBalance.ToDecimal();
    }
}