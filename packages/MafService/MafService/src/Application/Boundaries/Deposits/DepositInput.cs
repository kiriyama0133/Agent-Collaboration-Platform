using MafService.Application.Exceptions;
using MafService.Application.Interfaces;
using MafService.Domain.ValueObjects;

namespace MafService.Application.Boundaries.Deposits;

public sealed class DepositInput : IInputType
{
    public Guid AccountId { get; }
    public PositiveMoney Amount { get; }

    public DepositInput(in Guid accountId, PositiveMoney? amount)
    {
        if (accountId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(accountId)} cannot be empty.");
        }

        AccountId = accountId;
        Amount = amount ?? throw new InputValidationException($"{nameof(amount)} cannot be null.");
    }
}