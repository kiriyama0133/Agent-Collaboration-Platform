using System.Diagnostics;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;

namespace Maf.Rag.Application.UseCases;

/// <summary>
/// 知识库语义检索用例：先经 Ollama 将查询向量化，再经当前向量库适配器召回 Top-K 分段并补全文档元数据。
/// </summary>
internal sealed class SearchUseCases(
    IRagSettingsStore settings,
    IDocumentStore docs,
    IVectorDatabaseAdapterRegistry adapters,
    IOllamaGateway ollama)
{
    public async Task<RagSearchResponseDto> QueryAsync(
        string query,
        int? topK,
        double? minScore,
        string[]? documentIds,
        CancellationToken ct)
    {
        var cleanQuery = query?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(cleanQuery))
            throw new ArgumentException("检索关键词不能为空");

        var ollamaCfg = settings.GetOllamaConfig();
        if (!ollamaCfg.Enabled)
            throw new InvalidOperationException("尚未启用 Ollama 服务，请先在知识库设置中配置");
        if (string.IsNullOrWhiteSpace(ollamaCfg.EmbeddingModel))
            throw new InvalidOperationException("尚未选择嵌入模型，请先在知识库设置中选择模型");

        var dbCfg = settings.GetDatabaseSecretConfig();
        if (!dbCfg.Enabled)
            throw new InvalidOperationException("尚未启用向量数据库连接，请先在知识库设置中配置");

        var safeTopK = Math.Clamp(topK ?? 6, 1, 30);
        var safeMinScore = Math.Clamp(minScore ?? 0.2, 0.0, 1.0);

        var sw = Stopwatch.StartNew();
        var embed = await ollama
            .EmbedAsync(ollamaCfg.BaseUrl, ollamaCfg.EmbeddingModel, [cleanQuery], ollamaCfg.EmbeddingDimensions, ct)
            .ConfigureAwait(false);

        if (embed.Embeddings.Length == 0 || embed.Embeddings[0].Length == 0)
            throw new InvalidOperationException("Ollama 未返回有效的查询向量");

        var vector = embed.Embeddings[0];
        var rawHits = await adapters
            .Resolve(dbCfg.Engine)
            .SearchAsync(dbCfg, vector, safeTopK, safeMinScore, documentIds, ct)
            .ConfigureAwait(false);

        var docCache = new Dictionary<string, RagDocumentDto?>();
        var hits = new List<RagSearchHitDto>(rawHits.Count);
        foreach (var h in rawHits)
        {
            if (!docCache.TryGetValue(h.DocumentId, out var doc))
            {
                doc = docs.GetDocument(h.DocumentId);
                docCache[h.DocumentId] = doc;
            }
            if (doc is not null && !doc.Enabled) continue;

            hits.Add(new RagSearchHitDto(
                ChunkId: h.ChunkId,
                DocumentId: h.DocumentId,
                DocumentName: doc?.Name ?? h.DocumentId,
                SourceLabel: doc?.SourceLabel ?? string.Empty,
                HeadingPath: h.HeadingPath,
                Content: h.Content,
                Score: h.Score,
                ChunkIndex: h.ChunkIndex));
        }

        return new RagSearchResponseDto(
            Query: cleanQuery,
            EmbeddingModel: ollamaCfg.EmbeddingModel,
            Dimensions: vector.Length,
            ElapsedMs: sw.ElapsedMilliseconds,
            Hits: hits);
    }
}
