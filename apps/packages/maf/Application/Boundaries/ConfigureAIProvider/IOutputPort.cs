using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.ConfigureAIProvider;

public interface IOutputPort : IErrorHandler
{
    void Standard(ConfigureAIProviderOutput output);
}
