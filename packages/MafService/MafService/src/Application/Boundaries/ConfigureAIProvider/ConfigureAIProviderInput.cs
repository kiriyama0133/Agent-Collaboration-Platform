using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.ConfigureAIProvider;

public sealed class ConfigureAIProviderInput : IInputType
{
    public string Endpoint { get; }
    public string ApiKey { get; }
    public string ModelId { get; }
    public TimeSpan? NetworkTimeout { get; }

    public ConfigureAIProviderInput(string? endpoint, string? apiKey, string? modelId, TimeSpan? networkTimeout = null)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InputValidationException($"{nameof(endpoint)} cannot be null or empty.");
        }

        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out _))
        {
            throw new InputValidationException($"{nameof(endpoint)} must be a valid absolute URL.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InputValidationException($"{nameof(apiKey)} cannot be null or empty.");
        }

        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new InputValidationException($"{nameof(modelId)} cannot be null or empty.");
        }

        Endpoint = endpoint.Trim();
        ApiKey = apiKey.Trim();
        ModelId = modelId.Trim();
        NetworkTimeout = networkTimeout;
    }
}
