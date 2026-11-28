using FluentValidation;

namespace MafService.Application.Boundaries.Conversations;

public sealed class DeleteConversationInputValidator : AbstractValidator<DeleteConversationInput>
{
    public DeleteConversationInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
    }
}
