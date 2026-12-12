using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public interface IPinConversationOutputPort : IErrorHandler
{
    void Standard(PinConversationOutput output);
    void NotFound(string message);
}
