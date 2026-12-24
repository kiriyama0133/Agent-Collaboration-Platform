using System.Text.Json.Serialization;

namespace Maf.Rag.Contracts;

internal sealed record HostContext(string? ConnectionId, string? DataDir);

internal sealed record HostContextEnvelope(
    [property: JsonPropertyName("__context")] HostContext? Context);
