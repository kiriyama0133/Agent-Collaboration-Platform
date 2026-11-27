using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.GetCustomerDetails;

public sealed class GetCustomerDetailsInput : IInputType
{
    public Guid CustomerId { get; }

    public GetCustomerDetailsInput(Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(customerId)} cannot be empty.");
        }

        CustomerId = customerId;
    }
}