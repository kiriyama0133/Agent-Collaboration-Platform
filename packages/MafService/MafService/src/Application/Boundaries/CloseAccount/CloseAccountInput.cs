using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.CloseAccount;

public sealed class CloseAccountInput : IInputType
{
    public Guid AccountId { get; }

    public CloseAccountInput(in Guid accountId)
    {
        if (accountId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(accountId)} cannot be empty.");
        }

        AccountId = accountId;
    }
}