using FluentValidation;

namespace MafService.Application.Boundaries.ConfigureAIProvider;

public sealed class ConfigureAIProviderInputValidator : AbstractValidator<ConfigureAIProviderInput>
{
    public ConfigureAIProviderInputValidator()
    {
        RuleFor(x => x.Endpoint)
            .NotEmpty()
            .Must(uri => Uri.TryCreate(uri, UriKind.Absolute, out _))
            .WithMessage("Endpoint must be a valid absolute URL.");

        RuleFor(x => x.ApiKey).NotEmpty();
        RuleFor(x => x.ModelId).NotEmpty();
    }
}
