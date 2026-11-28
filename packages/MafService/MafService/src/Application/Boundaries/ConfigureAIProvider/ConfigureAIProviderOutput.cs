using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.ConfigureAIProvider;

public sealed class ConfigureAIProviderOutput(
    string endpoint,
    string modelId,
    string agentName,
    DateTime configuredAtUtc) : IOutputType
{
    public string Endpoint { get; } = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
    public string ModelId { get; } = modelId ?? throw new ArgumentNullException(nameof(modelId));
    public string AgentName { get; } = agentName ?? throw new ArgumentNullException(nameof(agentName));
    public DateTime ConfiguredAtUtc { get; } = configuredAtUtc;
}
