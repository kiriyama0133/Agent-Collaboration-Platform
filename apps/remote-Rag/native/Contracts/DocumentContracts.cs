namespace Maf.Rag.Contracts;

public sealed record RagSourceDto(
    string Id,
    string Path,
    string Name,
    bool WatchEnabled,
    int DocumentCount,
    long? LastScannedAt,
    long CreatedAt);

public sealed record RagDocumentDto(
    string Id,
    string? SourceId,
    string Name,
    string SourceLabel,
    string? FilePath,
    string Format,
    long SizeBytes,
    string ContentHash,
    string Status,
    string? ErrorMessage,
    int ChunkCount,
    bool Enabled,
    bool Pinned,
    string? Strategy,
    string? EmbeddingModel,
    long UpdatedAt);

public sealed record PagedDocumentsDto(
    IReadOnlyList<RagDocumentDto> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record RagChunkDto(
    string Id,
    string DocumentId,
    int ChunkIndex,
    string? HeadingPath,
    string Content,
    int TokenCount,
    bool Enabled);

public sealed record RagStatsDto(
    int TotalDocuments,
    int ReadyDocuments,
    int TotalChunks,
    int SourceCount,
    long TotalBytes);

public sealed record IndexQueueStatusDto(
    bool Running,
    int PendingCount,
    string? CurrentDocumentId,
    string? CurrentDocumentName,
    int ProcessedChunks,
    int TotalChunks,
    int Percent,
    string Stage,
    string? LastError,
    long UpdatedAt);

public sealed record ImportSummaryDto(
    int Added,
    int Updated,
    int Skipped,
    int Failed,
    string[] QueuedDocumentIds);

// IPC Request DTOs
internal sealed record ImportFilesRequest(string[] Paths, string? Strategy);
internal sealed record ImportFolderRequest(string Path, bool WatchEnabled, string? Strategy);
internal sealed record ImportTextRequest(string Title, string Content, string? SourceLabel, string? Strategy);
internal sealed record DocumentIdRequest(string Id);
internal sealed record DocumentIdsRequest(string[] Ids);
internal sealed record ToggleDocumentRequest(string Id, bool Enabled);
internal sealed record ToggleDocumentsBatchRequest(string[] Ids, bool Enabled);
internal sealed record PinDocumentRequest(string Id, bool Pinned);
internal sealed record ToggleChunkRequest(string ChunkId, bool Enabled);
internal sealed record ListDocumentsRequest(string? Status, string? Query, int? Page, int? PageSize);
