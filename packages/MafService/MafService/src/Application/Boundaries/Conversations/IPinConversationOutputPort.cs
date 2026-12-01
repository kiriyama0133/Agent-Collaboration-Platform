using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public interface IPinConversationOutputPort : IErrorHandler
{
    void Standard(PinConversationOutput output);
    void NotFound(string message);
}
