using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.ConfigureSearchProvider;

public interface IOutputPort : IErrorHandler
{
    void Standard(ConfigureSearchProviderOutput output);
}
