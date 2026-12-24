using System.Diagnostics;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.VectorAdapters;

/// <summary>
/// SQLite-vec 本地向量库适配器。
/// </summary>
internal sealed class SqliteVecAdapter : IVectorDatabaseAdapter
{
    public string Engine => "sqlite_vec";
    public bool SupportsPersistentSession => false;

    public Task<IDatabaseSession> OpenPersistentSessionAsync(DatabaseConfig config, CancellationToken ct) =>
        throw new NotSupportedException("SQLite-vec 使用本地文件访问");

    public Task<DatabaseConnectionStatus> ProbeOnceAsync(DatabaseConfig config, CancellationToken ct)
    {
        if (!config.Enabled)
            return Task.FromResult(DatabaseSettings.MakeStatus(config, "unconfigured"));

        var sw = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(config.Database))
            return Task.FromResult(DatabaseSettings.MakeStatus(config, "error", error: "请填写本地数据库文件路径"));

        var status = File.Exists(config.Database)
            ? DatabaseSettings.MakeStatus(config, "connected", serverVersion: "SQLite-vec", latencyMs: sw.ElapsedMilliseconds)
            : DatabaseSettings.MakeStatus(config, "error", error: $"文件不存在：{config.Database}");
        return Task.FromResult(status);
    }

    public Task UpsertDocumentVectorsAsync(
        DatabaseConfig config,
        string documentId,
        int dimensions,
        IReadOnlyList<VectorChunkRecord> records,
        CancellationToken ct) =>
        throw new NotSupportedException("SQLite-vec 向量写入适配器待接入，目前请使用 PostgreSQL (pgvector) 或 Qdrant");

    public Task DeleteDocumentsAsync(DatabaseConfig config, IReadOnlyList<string> documentIds, CancellationToken ct) =>
        Task.CompletedTask;

    public Task SetDocumentEnabledAsync(DatabaseConfig config, string documentId, bool enabled, CancellationToken ct) =>
        Task.CompletedTask;

    public Task SetChunkEnabledAsync(DatabaseConfig config, string chunkId, bool enabled, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
        DatabaseConfig config,
        float[] queryVector,
        int topK,
        double minScore,
        IReadOnlyList<string>? documentIds,
        CancellationToken ct) =>
        throw new NotSupportedException("SQLite-vec 检索适配器待接入，目前请使用 PostgreSQL (pgvector) 或 Qdrant");
}
