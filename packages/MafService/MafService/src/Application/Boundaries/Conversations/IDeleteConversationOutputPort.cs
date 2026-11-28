using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public interface IDeleteConversationOutputPort : IErrorHandler
{
    void Standard(DeleteConversationOutput output);
    void NotFound(string message);
}
