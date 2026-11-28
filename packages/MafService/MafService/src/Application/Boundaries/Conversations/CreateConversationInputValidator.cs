using FluentValidation;

namespace MafService.Application.Boundaries.Conversations;

public sealed class CreateConversationInputValidator : AbstractValidator<CreateConversationInput>
{
    public CreateConversationInputValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.AgentId).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ModelId).MaximumLength(100);
    }
}
