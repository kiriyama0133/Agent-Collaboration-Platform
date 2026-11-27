using MafService.Application.Exceptions;
using MafService.Application.Interfaces;
using MafService.Domain.ValueObjects;

namespace MafService.Application.Boundaries.Withdraws;

public sealed class WithdrawInput : IInputType
{
    public Guid AccountId { get; }
    public PositiveMoney Amount { get; }

    public WithdrawInput(Guid accountId, PositiveMoney? amount)
    {
        if (accountId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(accountId)} cannot be empty.");
        }

        if (amount == null)
        {
            throw new InputValidationException($"{nameof(amount)} cannot be null.");
        }

        AccountId = accountId;
        Amount = amount;
    }
}