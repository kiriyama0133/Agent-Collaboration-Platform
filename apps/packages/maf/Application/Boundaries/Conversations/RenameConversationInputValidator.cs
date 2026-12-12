using FluentValidation;

namespace Maf.Application.Boundaries.Conversations;

public sealed class RenameConversationInputValidator : AbstractValidator<RenameConversationInput>
{
    public RenameConversationInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
    }
}
