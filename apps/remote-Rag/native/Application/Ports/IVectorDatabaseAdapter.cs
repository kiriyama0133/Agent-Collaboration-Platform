using Maf.Rag.Contracts;

namespace Maf.Rag.Application.Ports;

internal sealed record VectorChunkRecord(
    string ChunkId,
    string DocumentId,
    int ChunkIndex,
    string? HeadingPath,
    string Content,
    bool Enabled,
    float[] Embedding);

internal sealed record VectorSearchHit(
    string ChunkId,
    string DocumentId,
    int ChunkIndex,
    string? HeadingPath,
    string Content,
    double Score);

internal interface IDatabaseSession : IAsyncDisposable
{
    DatabaseConnectionStatus InitialStatus { get; }
    Task<long> PingAsync(CancellationToken ct);
}

/// <summary>
/// 向量数据库适配器统一端口：每种向量数据库（pgvector / Qdrant / Milvus / Chroma / Weaviate / SQLite-vec）
/// 实现自己的连接保活探针与向量读写协议，业务层通过注册表按 Engine 路由，零分支耦合。
/// </summary>
internal interface IVectorDatabaseAdapter
{
    string Engine { get; }
    bool SupportsPersistentSession { get; }

    Task<IDatabaseSession> OpenPersistentSessionAsync(DatabaseConfig config, CancellationToken ct);
    Task<DatabaseConnectionStatus> ProbeOnceAsync(DatabaseConfig config, CancellationToken ct);

    Task UpsertDocumentVectorsAsync(
        DatabaseConfig config,
        string documentId,
        int dimensions,
        IReadOnlyList<VectorChunkRecord> records,
        CancellationToken ct);

    Task DeleteDocumentsAsync(DatabaseConfig config, IReadOnlyList<string> documentIds, CancellationToken ct);
    Task SetDocumentEnabledAsync(DatabaseConfig config, string documentId, bool enabled, CancellationToken ct);
    Task SetChunkEnabledAsync(DatabaseConfig config, string chunkId, bool enabled, CancellationToken ct);

    Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
        DatabaseConfig config,
        float[] queryVector,
        int topK,
        double minScore,
        IReadOnlyList<string>? documentIds,
        CancellationToken ct);
}

internal interface IVectorDatabaseAdapterRegistry
{
    IVectorDatabaseAdapter Resolve(string engine);
}
