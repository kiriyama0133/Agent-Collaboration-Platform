namespace Maf.Rag.Contracts;

public sealed record OllamaConfig(
    bool Enabled,
    string BaseUrl,
    int HeartbeatIntervalSeconds,
    string EmbeddingModel,
    int? EmbeddingDimensions);

public sealed record OllamaConnectionStatus(
    string State,
    string BaseUrl,
    string? Version,
    string? EmbeddingModel,
    int? EmbeddingDimensions,
    long? LatencyMs,
    string? Error,
    long CheckedAt);

public sealed record OllamaModelDto(
    string Name,
    long Size,
    string? Family,
    string? ParameterSize,
    string? QuantizationLevel,
    string? ModifiedAt,
    bool IsEmbedding,
    int? EmbeddingDimensions);

public sealed record OllamaModelDetailDto(
    string Model,
    string[] Capabilities,
    int? EmbeddingDimensions,
    int? ContextLength,
    string? Family,
    string? ParameterSize);

public sealed record OllamaPullStateDto(
    bool Running,
    string? Model,
    string Status,
    long Completed,
    long Total,
    int Percent,
    string? Error,
    long UpdatedAt);

public sealed record OllamaEmbedResultDto(
    string Model,
    int Dimensions,
    float[][] Embeddings);

internal sealed record OllamaListRequest(string? BaseUrl);
internal sealed record OllamaModelRequest(string? BaseUrl, string Model);
internal sealed record OllamaEmbedRequest(string? BaseUrl, string? Model, string[] Input, int? Dimensions);
