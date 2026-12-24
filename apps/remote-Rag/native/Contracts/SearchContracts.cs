namespace Maf.Rag.Contracts;

public sealed record RagSearchHitDto(
    string ChunkId,
    string DocumentId,
    string DocumentName,
    string SourceLabel,
    string? HeadingPath,
    string Content,
    double Score,
    int ChunkIndex);

public sealed record RagSearchResponseDto(
    string Query,
    string EmbeddingModel,
    int Dimensions,
    long ElapsedMs,
    IReadOnlyList<RagSearchHitDto> Hits);

internal sealed record RagSearchRequest(
    string Query,
    int? TopK,
    double? MinScore,
    string[]? DocumentIds);
