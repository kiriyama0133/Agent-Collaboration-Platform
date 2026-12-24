using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;
using Maf.Rag.Infrastructure.Persistence;

namespace Maf.Rag.Application.UseCases;

/// <summary>
/// 文档导入、目录增量扫描、分段管理与后台异步向量化队列用例。
/// </summary>
internal sealed class DocumentUseCases : IDisposable
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".txt"
    };

    private const int EmbedBatchSize = 16;

    private readonly IRagSettingsStore _settings;
    private readonly IDocumentStore _docs;
    private readonly IVectorDatabaseAdapterRegistry _adapters;
    private readonly IOllamaGateway _ollama;
    private readonly IReadOnlyList<IDocumentParser> _parsers;

    private readonly ConcurrentQueue<string> _queue = new();
    private readonly ConcurrentDictionary<string, byte> _queuedSet = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _workerCts = new();
    private readonly object _statusLock = new();

    private IndexQueueStatusDto _queueStatus = IdleStatus();
    private bool _disposed;

    public DocumentUseCases(
        IRagSettingsStore settings,
        IDocumentStore docs,
        IVectorDatabaseAdapterRegistry adapters,
        IOllamaGateway ollama,
        IReadOnlyList<IDocumentParser> parsers)
    {
        _settings = settings;
        _docs = docs;
        _adapters = adapters;
        _ollama = ollama;
        _parsers = parsers;

        foreach (var unfinishedId in _docs.ListUnfinishedDocumentIds())
            EnqueueDocument(unfinishedId);

        _ = Task.Run(() => RunWorkerLoopAsync(_workerCts.Token));
    }

    public PagedDocumentsDto ListDocuments(string? status, string? query, int page = 1, int pageSize = 20) =>
        _docs.ListDocuments(status, query, page, pageSize);

    public IReadOnlyList<RagSourceDto> ListSources() => _docs.ListSources();

    public RagStatsDto GetStats() => _docs.GetStats();

    public IndexQueueStatusDto GetQueueStatus()
    {
        lock (_statusLock) return _queueStatus with { PendingCount = _queue.Count };
    }

    public IReadOnlyList<RagChunkDto> ListChunks(string documentId) => _docs.ListChunks(documentId);

    public ImportSummaryDto ImportFiles(string[] paths, string? strategy)
    {
        if (paths is not { Length: > 0 })
            throw new ArgumentException("请选择至少一个文件");

        var added = 0;
        var updated = 0;
        var skipped = 0;
        var failed = 0;
        var queued = new List<string>();

        foreach (var rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath))
            {
                failed++;
                continue;
            }

            try
            {
                var outcome = IngestFileInternal(rawPath, sourceId: null, sourceLabel: "手动上传", strategy);
                if (outcome.DocId is not null) queued.Add(outcome.DocId);
                if (outcome.Kind == IngestKind.Added) added++;
                else if (outcome.Kind == IngestKind.Updated) updated++;
                else skipped++;
            }
            catch
            {
                failed++;
            }
        }

        return new ImportSummaryDto(added, updated, skipped, failed, [.. queued]);
    }

    public ImportSummaryDto ImportFolder(string folderPath, bool watchEnabled, string? strategy)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            throw new ArgumentException($"目录不存在：{folderPath}");

        var source = _docs.UpsertSource(folderPath, watchEnabled);
        return ScanSingleSource(source, strategy);
    }

    public ImportSummaryDto ScanAllSources()
    {
        var sources = _docs.ListSources();
        var added = 0;
        var updated = 0;
        var skipped = 0;
        var failed = 0;
        var queued = new List<string>();

        foreach (var source in sources)
        {
            if (!Directory.Exists(source.Path)) continue;
            var res = ScanSingleSource(source, strategy: null);
            added += res.Added;
            updated += res.Updated;
            skipped += res.Skipped;
            failed += res.Failed;
            queued.AddRange(res.QueuedDocumentIds);
        }

        return new ImportSummaryDto(added, updated, skipped, failed, [.. queued]);
    }

    public RagDocumentDto ImportText(string title, string content, string? sourceLabel, string? strategy)
    {
        var cleanTitle = string.IsNullOrWhiteSpace(title) ? $"文本笔记_{DateTime.Now:MMdd_HHmm}.md" : title.Trim();
        var cleanContent = content?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(cleanContent))
            throw new ArgumentException("请输入要导入的文本内容");

        var bytes = Encoding.UTF8.GetBytes(cleanContent);
        var hash = ComputeSha256(bytes);
        var ext = Path.GetExtension(cleanTitle);
        var format = string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase) ? "MD" : "TXT";

        var doc = _docs.UpsertDocument(
            existingId: null,
            sourceId: null,
            name: cleanTitle,
            sourceLabel: string.IsNullOrWhiteSpace(sourceLabel) ? "纯文本录入" : sourceLabel.Trim(),
            filePath: null,
            format: format,
            sizeBytes: bytes.LongLength,
            contentHash: hash,
            rawContent: cleanContent,
            strategy: strategy);

        EnqueueDocument(doc.Id);
        return doc;
    }

    public void ReindexDocuments(string[] ids)
    {
        if (ids is not { Length: > 0 }) return;
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (_docs.GetDocument(id) is not null)
                EnqueueDocument(id);
        }
    }

    public async Task<bool> SetDocumentEnabledAsync(string documentId, bool enabled, CancellationToken ct)
    {
        var updated = _docs.SetDocumentEnabled(documentId, enabled);
        if (updated)
        {
            var dbCfg = _settings.GetDatabaseSecretConfig();
            await _adapters.Resolve(dbCfg.Engine).SetDocumentEnabledAsync(dbCfg, documentId, enabled, ct)
                .ConfigureAwait(false);
        }
        return updated;
    }

    public async Task<int> SetDocumentsEnabledAsync(string[] ids, bool enabled, CancellationToken ct)
    {
        if (ids is not { Length: > 0 }) return 0;
        var updated = _docs.SetDocumentsEnabled(ids, enabled);
        var dbCfg = _settings.GetDatabaseSecretConfig();
        var adapter = _adapters.Resolve(dbCfg.Engine);
        foreach (var id in ids)
        {
            await adapter.SetDocumentEnabledAsync(dbCfg, id, enabled, ct).ConfigureAwait(false);
        }
        return updated;
    }

    public bool SetDocumentPinned(string documentId, bool pinned) =>
        _docs.SetDocumentPinned(documentId, pinned);

    public async Task<bool> SetChunkEnabledAsync(string chunkId, bool enabled, CancellationToken ct)
    {
        var updated = _docs.SetChunkEnabled(chunkId, enabled, out _);
        if (updated)
        {
            var dbCfg = _settings.GetDatabaseSecretConfig();
            await _adapters.Resolve(dbCfg.Engine).SetChunkEnabledAsync(dbCfg, chunkId, enabled, ct)
                .ConfigureAwait(false);
        }
        return updated;
    }

    public async Task DeleteDocumentsAsync(string[] ids, CancellationToken ct)
    {
        if (ids is not { Length: > 0 }) return;
        _docs.DeleteDocuments(ids);
        var dbCfg = _settings.GetDatabaseSecretConfig();
        await _adapters.Resolve(dbCfg.Engine).DeleteDocumentsAsync(dbCfg, ids, ct).ConfigureAwait(false);
    }

    public void DeleteSource(string sourceId) => _docs.DeleteSource(sourceId);

    private ImportSummaryDto ScanSingleSource(RagSourceDto source, string? strategy)
    {
        var added = 0;
        var updated = 0;
        var skipped = 0;
        var failed = 0;
        var queued = new List<string>();

        var files = Directory.EnumerateFiles(source.Path, "*.*", SearchOption.AllDirectories)
            .Where(p => SupportedExtensions.Contains(Path.GetExtension(p)))
            .Where(p => !IsIgnoredPath(p));

        foreach (var file in files)
        {
            try
            {
                var relDir = Path.GetRelativePath(source.Path, Path.GetDirectoryName(file) ?? source.Path);
                var label = relDir == "." ? source.Name : $"{source.Name}/{relDir.Replace('\\', '/')}";
                var outcome = IngestFileInternal(file, source.Id, label, strategy);
                if (outcome.DocId is not null) queued.Add(outcome.DocId);
                if (outcome.Kind == IngestKind.Added) added++;
                else if (outcome.Kind == IngestKind.Updated) updated++;
                else skipped++;
            }
            catch
            {
                failed++;
            }
        }

        _docs.TouchSourceScanned(source.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return new ImportSummaryDto(added, updated, skipped, failed, [.. queued]);
    }

    private (IngestKind Kind, string? DocId) IngestFileInternal(
        string filePath,
        string? sourceId,
        string sourceLabel,
        string? strategy)
    {
        var fullPath = Path.GetFullPath(filePath);
        var info = new FileInfo(fullPath);
        var bytes = File.ReadAllBytes(fullPath);
        var hash = ComputeSha256(bytes);

        var existing = _docs.FindByFilePath(fullPath);
        if (existing is not null && existing.ContentHash == hash && existing.Status == "ready")
            return (IngestKind.Skipped, null);

        var format = NormalizeFormat(info.Extension);
        var doc = _docs.UpsertDocument(
            existingId: existing?.Id,
            sourceId: sourceId,
            name: info.Name,
            sourceLabel: sourceLabel,
            filePath: fullPath,
            format: format,
            sizeBytes: info.Length,
            contentHash: hash,
            rawContent: null,
            strategy: strategy);

        EnqueueDocument(doc.Id);
        return (existing is null ? IngestKind.Added : IngestKind.Updated, doc.Id);
    }

    private void EnqueueDocument(string documentId)
    {
        if (_queuedSet.TryAdd(documentId, 0))
        {
            _queue.Enqueue(documentId);
            _signal.Release();
        }
    }

    private async Task RunWorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            while (_queue.TryDequeue(out var docId))
            {
                _queuedSet.TryRemove(docId, out _);
                if (ct.IsCancellationRequested) break;
                await ProcessDocumentAsync(docId, ct).ConfigureAwait(false);
            }

            SetQueueStatus(IdleStatus());
        }
    }

    private async Task ProcessDocumentAsync(string docId, CancellationToken ct)
    {
        var doc = _docs.GetDocument(docId);
        if (doc is null) return;

        _docs.MarkIndexing(docId);
        SetQueueStatus(new IndexQueueStatusDto(
            Running: true,
            PendingCount: _queue.Count,
            CurrentDocumentId: doc.Id,
            CurrentDocumentName: doc.Name,
            ProcessedChunks: 0,
            TotalChunks: 0,
            Percent: 5,
            Stage: "正在解析与切分文档…",
            LastError: null,
            UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));

        try
        {
            var rawText = !string.IsNullOrWhiteSpace(doc.FilePath) && File.Exists(doc.FilePath)
                ? await File.ReadAllTextAsync(doc.FilePath, Encoding.UTF8, ct).ConfigureAwait(false)
                : _docs.GetRawContent(doc.Id);

            if (string.IsNullOrWhiteSpace(rawText))
                throw new InvalidOperationException("文档内容为空或源文件已不存在");

            var parser = _parsers.First(p => p.CanParse(doc.Format));
            var parsed = parser.Parse(doc.Name, rawText);
            var chunkCfg = _settings.GetChunkingConfig();
            var drafts = TextChunker.Chunk(parsed, chunkCfg, doc.Strategy);

            if (drafts.Count == 0)
                throw new InvalidOperationException("切分后无有效文本分段");

            // 切分完成后立即落盘分段预览，无需等待向量化完成即可查看分段
            _docs.SaveDraftChunks(doc.Id, drafts);

            var ollamaCfg = _settings.GetOllamaConfig();
            if (!ollamaCfg.Enabled)
                throw new InvalidOperationException("尚未启用 Ollama 服务，请先在设置中配置");
            if (string.IsNullOrWhiteSpace(ollamaCfg.EmbeddingModel))
                throw new InvalidOperationException("尚未选择嵌入模型，请先在设置中选择 Ollama 嵌入模型");

            var records = new List<VectorChunkRecord>(drafts.Count);
            var dimensions = ollamaCfg.EmbeddingDimensions ?? 0;

            for (var offset = 0; offset < drafts.Count; offset += EmbedBatchSize)
            {
                var batch = drafts.Skip(offset).Take(EmbedBatchSize).ToArray();
                var inputs = batch.Select(b => b.Content).ToArray();

                var embedRes = await _ollama.EmbedAsync(
                    ollamaCfg.BaseUrl,
                    ollamaCfg.EmbeddingModel,
                    inputs,
                    ollamaCfg.EmbeddingDimensions,
                    ct).ConfigureAwait(false);

                if (embedRes.Embeddings.Length != batch.Length)
                    throw new InvalidOperationException("Ollama 返回的向量数量与分段数不匹配");

                if (dimensions == 0) dimensions = embedRes.Dimensions;

                for (var i = 0; i < batch.Length; i++)
                {
                    var d = batch[i];
                    records.Add(new VectorChunkRecord(
                        ChunkId: SqliteDocumentStore.BuildChunkId(doc.Id, d.ChunkIndex),
                        DocumentId: doc.Id,
                        ChunkIndex: d.ChunkIndex,
                        HeadingPath: d.HeadingPath,
                        Content: d.Content,
                        Enabled: doc.Enabled,
                        Embedding: embedRes.Embeddings[i]));
                }

                var processed = Math.Min(offset + batch.Length, drafts.Count);
                var pct = 10 + (int)Math.Round(processed * 80.0 / drafts.Count);
                SetQueueStatus(new IndexQueueStatusDto(
                    Running: true,
                    PendingCount: _queue.Count,
                    CurrentDocumentId: doc.Id,
                    CurrentDocumentName: doc.Name,
                    ProcessedChunks: processed,
                    TotalChunks: drafts.Count,
                    Percent: Math.Clamp(pct, 10, 90),
                    Stage: $"正在生成向量 ({processed}/{drafts.Count} 段)",
                    LastError: null,
                    UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            }

            SetQueueStatus(new IndexQueueStatusDto(
                Running: true,
                PendingCount: _queue.Count,
                CurrentDocumentId: doc.Id,
                CurrentDocumentName: doc.Name,
                ProcessedChunks: drafts.Count,
                TotalChunks: drafts.Count,
                Percent: 95,
                Stage: "正在写入 pgvector 向量库…",
                LastError: null,
                UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));

            var dbCfg = _settings.GetDatabaseSecretConfig();
            if (!dbCfg.Enabled)
                throw new InvalidOperationException("尚未启用向量数据库连接，请先在知识库设置中配置");

            await _adapters.Resolve(dbCfg.Engine)
                .UpsertDocumentVectorsAsync(dbCfg, doc.Id, dimensions, records, ct)
                .ConfigureAwait(false);

            _docs.MarkReady(doc.Id, drafts, ollamaCfg.EmbeddingModel);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _docs.MarkError(doc.Id, ex.Message);
            SetQueueStatus(new IndexQueueStatusDto(
                Running: false,
                PendingCount: _queue.Count,
                CurrentDocumentId: doc.Id,
                CurrentDocumentName: doc.Name,
                ProcessedChunks: 0,
                TotalChunks: 0,
                Percent: 0,
                Stage: "索引失败",
                LastError: ex.Message,
                UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }
    }

    private void SetQueueStatus(IndexQueueStatusDto status)
    {
        lock (_statusLock) _queueStatus = status;
    }

    private static IndexQueueStatusDto IdleStatus() => new(
        Running: false,
        PendingCount: 0,
        CurrentDocumentId: null,
        CurrentDocumentName: null,
        ProcessedChunks: 0,
        TotalChunks: 0,
        Percent: 0,
        Stage: "空闲",
        LastError: null,
        UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    private static string NormalizeFormat(string ext) => ext.ToLowerInvariant() switch
    {
        ".md" or ".markdown" => "MD",
        ".pdf" => "PDF",
        ".docx" => "DOCX",
        _ => "TXT"
    };

    private static bool IsIgnoredPath(string path)
    {
        var segments = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s =>
            s.StartsWith('.')
            || string.Equals(s, "node_modules", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "dist", StringComparison.OrdinalIgnoreCase));
    }

    private static string ComputeSha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private enum IngestKind { Added, Updated, Skipped }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _workerCts.Cancel(); } catch { }
        _workerCts.Dispose();
        _signal.Dispose();
    }
}
