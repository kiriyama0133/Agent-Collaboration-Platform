using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class StartChatTurnInput : IInputType
{
    public Guid ConversationId { get; }
    public string Prompt { get; }
    public int HistoryWindow { get; }

    /// <summary>随这条提问一起发来的图片。没有图片时是空数组，不是 null</summary>
    public IReadOnlyList<ChatAttachment> Attachments { get; }

    public StartChatTurnInput(
        Guid conversationId,
        string? prompt,
        int historyWindow = 40,
        IReadOnlyList<ChatAttachment>? attachments = null)
    {
        if (conversationId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(conversationId)} cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new InputValidationException($"{nameof(prompt)} cannot be null or empty.");
        }

        if (historyWindow <= 0 || historyWindow > 200)
        {
            throw new InputValidationException($"{nameof(historyWindow)} must be between 1 and 200.");
        }

        ConversationId = conversationId;
        Prompt = prompt.Trim();
        HistoryWindow = historyWindow;
        Attachments = ChatAttachments.Accept(attachments, nameof(attachments));
    }
}
