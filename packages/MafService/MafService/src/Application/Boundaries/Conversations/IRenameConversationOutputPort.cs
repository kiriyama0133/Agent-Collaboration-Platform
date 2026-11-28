using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public interface IRenameConversationOutputPort : IErrorHandler
{
    void Standard(RenameConversationOutput output);
    void NotFound(string message);
}
