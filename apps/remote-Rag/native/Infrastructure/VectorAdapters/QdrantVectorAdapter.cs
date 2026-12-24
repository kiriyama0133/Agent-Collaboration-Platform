using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.VectorAdapters;

/// <summary>
/// Qdrant REST 适配器：支持健康探测、集合自动创建、向量点写入、按文档过滤删除与 payload 启停同步。
/// </summary>
internal sealed class QdrantVectorAdapter : IVectorDatabaseAdapter, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public string Engine => "qdrant";
    public bool SupportsPersistentSession => false;

    public Task<IDatabaseSession> OpenPersistentSessionAsync(DatabaseConfig config, CancellationToken ct) =>
        throw new NotSupportedException("Qdrant 使用无状态 HTTP 连接");

    public async Task<DatabaseConnectionStatus> ProbeOnceAsync(DatabaseConfig config, CancellationToken ct)
    {
        if (!config.Enabled)
            return DatabaseSettings.MakeStatus(config, "unconfigured");

        var sw = Stopwatch.StartNew();
        try
        {
            using var req = CreateRequest(HttpMethod.Get, $"{BaseUrl(config)}/", config);
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            using var doc = await JsonDocument.ParseAsync(
                await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
                cancellationToken: ct).ConfigureAwait(false);
            var version = doc.RootElement.TryGetProperty("version", out var v)
                ? $"Qdrant v{v.GetString()}"
                : "Qdrant";

            return DatabaseSettings.MakeStatus(config, "connected", serverVersion: version, latencyMs: sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return DatabaseSettings.MakeStatus(config, "error", latencyMs: sw.ElapsedMilliseconds, error: ex.Message);
        }
    }

    public async Task UpsertDocumentVectorsAsync(
        DatabaseConfig config,
        string documentId,
        int dimensions,
        IReadOnlyList<VectorChunkRecord> records,
        CancellationToken ct)
    {
        var collection = CollectionName(config);
        await EnsureCollectionAsync(config, collection, dimensions, ct).ConfigureAwait(false);
        await DeleteDocumentsAsync(config, [documentId], ct).ConfigureAwait(false);

        var points = records.Select(r => new
        {
            id = DeterministicGuid(r.ChunkId),
            vector = r.Embedding,
            payload = new
            {
                chunk_id = r.ChunkId,
                doc_id = r.DocumentId,
                chunk_index = r.ChunkIndex,
                heading_path = r.HeadingPath,
                content = r.Content,
                enabled = r.Enabled
            }
        }).ToArray();

        using var req = CreateRequest(
            HttpMethod.Put,
            $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}/points?wait=true",
            config,
            new { points });
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
    }

    public async Task DeleteDocumentsAsync(DatabaseConfig config, IReadOnlyList<string> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0 || !config.Enabled) return;
        try
        {
            var collection = CollectionName(config);
            var body = new
            {
                filter = new
                {
                    must = new[]
                    {
                        new { key = "doc_id", match = new { any = documentIds.ToArray() } }
                    }
                }
            };
            using var req = CreateRequest(
                HttpMethod.Post,
                $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}/points/delete?wait=true",
                config,
                body);
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            _ = resp.IsSuccessStatusCode;
        }
        catch { }
    }

    public async Task SetDocumentEnabledAsync(DatabaseConfig config, string documentId, bool enabled, CancellationToken ct)
    {
        if (!config.Enabled) return;
        try
        {
            var collection = CollectionName(config);
            var body = new
            {
                payload = new { enabled },
                filter = new
                {
                    must = new[] { new { key = "doc_id", match = new { value = documentId } } }
                }
            };
            using var req = CreateRequest(
                HttpMethod.Post,
                $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}/points/payload?wait=true",
                config,
                body);
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            _ = resp.IsSuccessStatusCode;
        }
        catch { }
    }

    public async Task SetChunkEnabledAsync(DatabaseConfig config, string chunkId, bool enabled, CancellationToken ct)
    {
        if (!config.Enabled) return;
        try
        {
            var collection = CollectionName(config);
            var body = new
            {
                payload = new { enabled },
                points = new[] { DeterministicGuid(chunkId) }
            };
            using var req = CreateRequest(
                HttpMethod.Post,
                $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}/points/payload?wait=true",
                config,
                body);
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            _ = resp.IsSuccessStatusCode;
        }
        catch { }
    }

    public async Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
        DatabaseConfig config,
        float[] queryVector,
        int topK,
        double minScore,
        IReadOnlyList<string>? documentIds,
        CancellationToken ct)
    {
        var collection = CollectionName(config);
        var must = new List<object>
        {
            new { key = "enabled", match = new { value = true } }
        };
        if (documentIds is { Count: > 0 })
            must.Add(new { key = "doc_id", match = new { any = documentIds.ToArray() } });

        var body = new
        {
            vector = queryVector,
            limit = topK,
            score_threshold = minScore > 0 ? (double?)minScore : null,
            with_payload = true,
            filter = new { must }
        };

        using var req = CreateRequest(
            HttpMethod.Post,
            $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}/points/search",
            config,
            body);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            cancellationToken: ct).ConfigureAwait(false);

        var hits = new List<VectorSearchHit>();
        if (!doc.RootElement.TryGetProperty("result", out var resultEl) || resultEl.ValueKind != JsonValueKind.Array)
            return hits;

        foreach (var item in resultEl.EnumerateArray())
        {
            var score = item.TryGetProperty("score", out var sc) ? sc.GetDouble() : 0d;
            if (score < minScore) continue;
            if (!item.TryGetProperty("payload", out var pl) || pl.ValueKind != JsonValueKind.Object) continue;

            var chunkId = pl.TryGetProperty("chunk_id", out var cid) ? cid.GetString() ?? string.Empty : string.Empty;
            var docId = pl.TryGetProperty("doc_id", out var did) ? did.GetString() ?? string.Empty : string.Empty;
            var chunkIdx = pl.TryGetProperty("chunk_index", out var cidx) && cidx.TryGetInt32(out var iv) ? iv : 0;
            var heading = pl.TryGetProperty("heading_path", out var hp) ? hp.GetString() : null;
            var content = pl.TryGetProperty("content", out var ctEl) ? ctEl.GetString() ?? string.Empty : string.Empty;

            hits.Add(new VectorSearchHit(chunkId, docId, chunkIdx, heading, content, Math.Round(score, 4)));
        }

        return hits;
    }

    private async Task EnsureCollectionAsync(DatabaseConfig config, string collection, int dimensions, CancellationToken ct)
    {
        using var check = CreateRequest(HttpMethod.Get, $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}", config);
        using var checkResp = await _http.SendAsync(check, ct).ConfigureAwait(false);
        if (checkResp.IsSuccessStatusCode) return;

        using var create = CreateRequest(
            HttpMethod.Put,
            $"{BaseUrl(config)}/collections/{Uri.EscapeDataString(collection)}",
            config,
            new { vectors = new { size = dimensions, distance = "Cosine" } });
        using var createResp = await _http.SendAsync(create, ct).ConfigureAwait(false);
        createResp.EnsureSuccessStatusCode();
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, DatabaseConfig config, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        if (!string.IsNullOrWhiteSpace(config.Password))
            req.Headers.TryAddWithoutValidation("api-key", config.Password);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        return req;
    }

    private static string BaseUrl(DatabaseConfig config)
    {
        var scheme = config.Ssl ? "https" : "http";
        return $"{scheme}://{config.Host}:{config.Port}";
    }

    private static string CollectionName(DatabaseConfig config) =>
        string.IsNullOrWhiteSpace(config.Database) ? "rag_chunks" : config.Database.Trim();

    private static string DeterministicGuid(string input)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash).ToString();
    }

    public void Dispose() => _http.Dispose();
}
