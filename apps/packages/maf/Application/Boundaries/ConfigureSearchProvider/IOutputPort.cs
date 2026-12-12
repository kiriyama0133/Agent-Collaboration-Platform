using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.ConfigureSearchProvider;

public interface IOutputPort : IErrorHandler
{
    void Standard(ConfigureSearchProviderOutput output);
}
