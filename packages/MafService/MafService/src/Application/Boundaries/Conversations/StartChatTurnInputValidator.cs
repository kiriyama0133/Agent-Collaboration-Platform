using FluentValidation;

namespace MafService.Application.Boundaries.Conversations;

public sealed class StartChatTurnInputValidator : AbstractValidator<StartChatTurnInput>
{
    public StartChatTurnInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(32000);
        RuleFor(x => x.HistoryWindow).InclusiveBetween(1, 200);
    }
}
