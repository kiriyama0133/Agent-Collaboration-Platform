using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.ConfigureSearchProvider;

public sealed record ConfigureSearchProviderOutput(
    string ProviderId,
    string Endpoint,
    int MaxResults,
    bool HasApiKey) : IOutputType;
