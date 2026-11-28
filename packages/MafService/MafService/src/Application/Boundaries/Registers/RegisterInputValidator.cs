using FluentValidation;

namespace MafService.Application.Boundaries.Registers;

public sealed class RegisterInputValidator : AbstractValidator<RegisterInput>
{
    public RegisterInputValidator()
    {
        RuleFor(x => x.SSN).NotNull();
        RuleFor(x => x.Name).NotNull();
        RuleFor(x => x.InitialAmount).NotNull();
    }
}
