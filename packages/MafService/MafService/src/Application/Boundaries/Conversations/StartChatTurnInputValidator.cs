using FluentValidation;

namespace MafService.Application.Boundaries.Conversations;

public sealed class StartChatTurnInputValidator : AbstractValidator<StartChatTurnInput>
{
    public StartChatTurnInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(32000);
        RuleFor(x => x.HistoryWindow).InclusiveBetween(1, 200);
        RuleFor(x => x.Attachments)
            .Must(list => list.Count <= ChatAttachment.MaxPerMessage)
            .WithMessage($"最多 {ChatAttachment.MaxPerMessage} 张图片");
        RuleForEach(x => x.Attachments).Must(attachment => attachment.IsSupportedImage)
            .WithMessage("只支持 png / jpeg / webp 图片");
    }
}
