using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.GetAccountDetails;

public sealed class GetAccountDetailsInput : IInputType
{
    public Guid AccountId { get; }

    public GetAccountDetailsInput(in Guid accountId)
    {
        if (accountId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(accountId)} cannot be empty.");
        }

        AccountId = accountId;
    }
}