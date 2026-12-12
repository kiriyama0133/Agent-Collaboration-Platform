using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public interface ICreateConversationOutputPort : IErrorHandler
{
    void Standard(CreateConversationOutput output);
}
