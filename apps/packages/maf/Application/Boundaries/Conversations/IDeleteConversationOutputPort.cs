using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public interface IDeleteConversationOutputPort : IErrorHandler
{
    void Standard(DeleteConversationOutput output);
    void NotFound(string message);
}
