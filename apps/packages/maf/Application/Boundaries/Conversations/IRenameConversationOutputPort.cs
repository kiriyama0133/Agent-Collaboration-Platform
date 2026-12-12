using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public interface IRenameConversationOutputPort : IErrorHandler
{
    void Standard(RenameConversationOutput output);
    void NotFound(string message);
}
