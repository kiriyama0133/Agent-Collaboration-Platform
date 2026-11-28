using FluentValidation;

namespace MafService.Application.Boundaries.GetCustomerDetails;

public sealed class GetCustomerDetailsInputValidator : AbstractValidator<GetCustomerDetailsInput>
{
    public GetCustomerDetailsInputValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
    }
}
