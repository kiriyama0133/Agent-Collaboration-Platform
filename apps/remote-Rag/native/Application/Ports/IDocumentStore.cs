using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Application.Ports;

internal interface IDocumentStore
{
    void Initialize(string databasePath);

    IReadOnlyList<RagSourceDto> ListSources();
    RagSourceDto UpsertSource(string path, bool watchEnabled);
    void TouchSourceScanned(string sourceId, long timestamp);
    void DeleteSource(string sourceId);

    PagedDocumentsDto ListDocuments(string? status = null, string? query = null, int page = 1, int pageSize = 20);
    RagDocumentDto? GetDocument(string id);
    RagDocumentDto? FindByFilePath(string filePath);
    RagDocumentDto UpsertDocument(
        string? existingId,
        string? sourceId,
        string name,
        string sourceLabel,
        string? filePath,
        string format,
        long sizeBytes,
        string contentHash,
        string? rawContent,
        string? strategy);
    string? GetRawContent(string documentId);

    IReadOnlyList<string> ListUnfinishedDocumentIds();
    void MarkIndexing(string documentId);
    void SaveDraftChunks(string documentId, IReadOnlyList<ChunkDraft> chunks);
    void MarkReady(string documentId, IReadOnlyList<ChunkDraft> chunks, string embeddingModel);
    void MarkError(string documentId, string errorMessage);

    bool SetDocumentEnabled(string documentId, bool enabled);
    int SetDocumentsEnabled(IReadOnlyList<string> ids, bool enabled);
    bool SetDocumentPinned(string documentId, bool pinned);
    void DeleteDocuments(IReadOnlyList<string> ids);

    IReadOnlyList<RagChunkDto> ListChunks(string documentId);
    bool SetChunkEnabled(string chunkId, bool enabled, out string? documentId);

    RagStatsDto GetStats();
}
