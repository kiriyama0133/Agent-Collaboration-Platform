using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public interface IStartChatTurnOutputPort : IErrorHandler
{
    void Standard(StartChatTurnOutput output);
    void NotFound(string message);
}
