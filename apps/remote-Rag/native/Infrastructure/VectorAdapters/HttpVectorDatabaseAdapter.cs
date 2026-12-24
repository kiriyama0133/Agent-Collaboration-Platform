using System.Diagnostics;
using System.Net.Sockets;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.VectorAdapters;

/// <summary>
/// Milvus / Chroma / Weaviate HTTP 探活适配器与扩展骨架。
/// </summary>
internal sealed class HttpVectorDatabaseAdapter(string engine, string displayName, string probePath)
    : IVectorDatabaseAdapter, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public string Engine => engine;
    public bool SupportsPersistentSession => false;

    public Task<IDatabaseSession> OpenPersistentSessionAsync(DatabaseConfig config, CancellationToken ct) =>
        throw new NotSupportedException($"{displayName} 使用无状态连接");

    public async Task<DatabaseConnectionStatus> ProbeOnceAsync(DatabaseConfig config, CancellationToken ct)
    {
        if (!config.Enabled)
            return DatabaseSettings.MakeStatus(config, "unconfigured");

        var sw = Stopwatch.StartNew();
        var scheme = config.Ssl ? "https" : "http";
        var url = $"{scheme}://{config.Host}:{config.Port}{probePath}";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(config.Password))
                req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {config.Password}");
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                return DatabaseSettings.MakeStatus(
                    config, "connected", serverVersion: displayName, latencyMs: sw.ElapsedMilliseconds);
            }
        }
        catch { }

        // 回退 TCP 端口可达性检测（例如 Milvus gRPC 19530）
        try
        {
            using var tcp = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));
            await tcp.ConnectAsync(config.Host, config.Port, timeoutCts.Token).ConfigureAwait(false);
            return DatabaseSettings.MakeStatus(
                config, "connected", serverVersion: displayName, latencyMs: sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return DatabaseSettings.MakeStatus(config, "error", latencyMs: sw.ElapsedMilliseconds, error: ex.Message);
        }
    }

    public Task UpsertDocumentVectorsAsync(
        DatabaseConfig config,
        string documentId,
        int dimensions,
        IReadOnlyList<VectorChunkRecord> records,
        CancellationToken ct) =>
        throw new NotSupportedException($"{displayName} 向量写入适配器待接入，目前请使用 PostgreSQL (pgvector) 或 Qdrant");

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
        throw new NotSupportedException($"{displayName} 检索适配器待接入，目前请使用 PostgreSQL (pgvector) 或 Qdrant");

    public void Dispose() => _http.Dispose();
}
