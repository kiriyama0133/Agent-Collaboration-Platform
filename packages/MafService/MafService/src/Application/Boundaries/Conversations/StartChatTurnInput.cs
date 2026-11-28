using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class StartChatTurnInput : IInputType
{
    public Guid ConversationId { get; }
    public string Prompt { get; }
    public int HistoryWindow { get; }

    public StartChatTurnInput(Guid conversationId, string? prompt, int historyWindow = 40)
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
    }
}
