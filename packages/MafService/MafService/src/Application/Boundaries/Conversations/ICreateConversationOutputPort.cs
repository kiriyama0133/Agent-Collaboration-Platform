using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public interface ICreateConversationOutputPort : IErrorHandler
{
    void Standard(CreateConversationOutput output);
}
