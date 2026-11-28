using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.ConfigureAIProvider;

public interface IOutputPort : IErrorHandler
{
    void Standard(ConfigureAIProviderOutput output);
}
