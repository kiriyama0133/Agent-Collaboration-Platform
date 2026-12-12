using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public interface IStartChatTurnOutputPort : IErrorHandler
{
    void Standard(StartChatTurnOutput output);
    void NotFound(string message);
}
