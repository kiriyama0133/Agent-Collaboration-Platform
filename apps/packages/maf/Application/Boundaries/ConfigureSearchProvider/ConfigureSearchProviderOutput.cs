using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.ConfigureSearchProvider;

public sealed record ConfigureSearchProviderOutput(
    string ProviderId,
    string Endpoint,
    int MaxResults,
    bool HasApiKey) : IOutputType;
