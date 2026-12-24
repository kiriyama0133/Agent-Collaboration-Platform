using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;
using Microsoft.Data.Sqlite;

namespace Maf.Rag.Infrastructure.Persistence;

internal sealed class SqliteDocumentStore : IDocumentStore
{
    private readonly object _gate = new();
    private string _connectionString = string.Empty;

    public void Initialize(string databasePath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true
        }.ToString();

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS rag_sources (
                id TEXT PRIMARY KEY,
                path TEXT NOT NULL UNIQUE,
                name TEXT NOT NULL,
                watch_enabled INTEGER NOT NULL DEFAULT 1,
                last_scanned_at INTEGER,
                created_at INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS rag_documents (
                id TEXT PRIMARY KEY,
                source_id TEXT REFERENCES rag_sources(id) ON DELETE SET NULL,
                name TEXT NOT NULL,
                source_label TEXT NOT NULL,
                file_path TEXT,
                format TEXT NOT NULL,
                size_bytes INTEGER NOT NULL DEFAULT 0,
                content_hash TEXT NOT NULL,
                raw_content TEXT,
                status TEXT NOT NULL DEFAULT 'pending',
                error_message TEXT,
                chunk_count INTEGER NOT NULL DEFAULT 0,
                enabled INTEGER NOT NULL DEFAULT 1,
                pinned INTEGER NOT NULL DEFAULT 0,
                strategy TEXT,
                embedding_model TEXT,
                updated_at INTEGER NOT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS idx_rag_documents_file_path
                ON rag_documents(file_path) WHERE file_path IS NOT NULL;

            CREATE TABLE IF NOT EXISTS rag_chunks (
                id TEXT PRIMARY KEY,
                document_id TEXT NOT NULL REFERENCES rag_documents(id) ON DELETE CASCADE,
                chunk_index INTEGER NOT NULL,
                heading_path TEXT,
                content TEXT NOT NULL,
                token_count INTEGER NOT NULL DEFAULT 0,
                enabled INTEGER NOT NULL DEFAULT 1
            );

            CREATE INDEX IF NOT EXISTS idx_rag_chunks_doc
                ON rag_chunks(document_id, chunk_index);
            """;
        cmd.ExecuteNonQuery();

        EnsurePinnedColumn(conn);
    }

    private static void EnsurePinnedColumn(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "PRAGMA table_info(rag_documents);";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), "pinned", StringComparison.OrdinalIgnoreCase))
                return;
        }
        using var alter = conn.CreateCommand();
        alter.CommandText = "ALTER TABLE rag_documents ADD COLUMN pinned INTEGER NOT NULL DEFAULT 0;";
        alter.ExecuteNonQuery();
    }

    public IReadOnlyList<RagSourceDto> ListSources()
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT s.id, s.path, s.name, s.watch_enabled,
                       (SELECT COUNT(*) FROM rag_documents d WHERE d.source_id = s.id) AS doc_count,
                       s.last_scanned_at, s.created_at
                FROM rag_sources s
                ORDER BY s.created_at DESC;
                """;
            using var reader = cmd.ExecuteReader();
            var list = new List<RagSourceDto>();
            while (reader.Read())
            {
                list.Add(new RagSourceDto(
                    Id: reader.GetString(0),
                    Path: reader.GetString(1),
                    Name: reader.GetString(2),
                    WatchEnabled: reader.GetInt32(3) != 0,
                    DocumentCount: reader.GetInt32(4),
                    LastScannedAt: reader.IsDBNull(5) ? null : reader.GetInt64(5),
                    CreatedAt: reader.GetInt64(6)));
            }
            return list;
        }
    }

    public RagSourceDto UpsertSource(string path, bool watchEnabled)
    {
        var fullPath = Path.GetFullPath(path.Trim());
        var name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = fullPath;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        lock (_gate)
        {
            using var conn = Open();
            string id;
            using (var check = conn.CreateCommand())
            {
                check.CommandText = "SELECT id FROM rag_sources WHERE path = $path;";
                check.Parameters.AddWithValue("$path", fullPath);
                id = check.ExecuteScalar() as string ?? Guid.NewGuid().ToString("N");
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO rag_sources (id, path, name, watch_enabled, created_at)
                    VALUES ($id, $path, $name, $watch, $now)
                    ON CONFLICT(path) DO UPDATE SET watch_enabled = excluded.watch_enabled, name = excluded.name;
                    """;
                cmd.Parameters.AddWithValue("$id", id);
                cmd.Parameters.AddWithValue("$path", fullPath);
                cmd.Parameters.AddWithValue("$name", name);
                cmd.Parameters.AddWithValue("$watch", watchEnabled ? 1 : 0);
                cmd.Parameters.AddWithValue("$now", now);
                cmd.ExecuteNonQuery();
            }

            return ListSources().First(s => s.Id == id || string.Equals(s.Path, fullPath, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void TouchSourceScanned(string sourceId, long timestamp)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_sources SET last_scanned_at = $ts WHERE id = $id;";
            cmd.Parameters.AddWithValue("$ts", timestamp);
            cmd.Parameters.AddWithValue("$id", sourceId);
            cmd.ExecuteNonQuery();
        }
    }

    public void DeleteSource(string sourceId)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM rag_sources WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", sourceId);
            cmd.ExecuteNonQuery();
        }
    }

    public PagedDocumentsDto ListDocuments(string? status = null, string? query = null, int page = 1, int pageSize = 20)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);
        var offset = (safePage - 1) * safePageSize;

        lock (_gate)
        {
            using var conn = Open();
            var clauses = new List<string>();
            string? statusParam = null;
            string? queryParam = null;

            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(status, "indexing", StringComparison.OrdinalIgnoreCase))
                {
                    clauses.Add("status IN ('pending', 'indexing')");
                }
                else
                {
                    clauses.Add("status = $status");
                    statusParam = status.Trim().ToLowerInvariant();
                }
            }

            if (!string.IsNullOrWhiteSpace(query))
            {
                clauses.Add("(LOWER(name) LIKE $q OR LOWER(source_label) LIKE $q OR LOWER(format) LIKE $q)");
                queryParam = $"%{query.Trim().ToLowerInvariant()}%";
            }

            var where = clauses.Count > 0 ? $"WHERE {string.Join(" AND ", clauses)}" : string.Empty;

            int total;
            using (var countCmd = conn.CreateCommand())
            {
                countCmd.CommandText = $"SELECT COUNT(*) FROM rag_documents {where};";
                if (statusParam is not null) countCmd.Parameters.AddWithValue("$status", statusParam);
                if (queryParam is not null) countCmd.Parameters.AddWithValue("$q", queryParam);
                total = Convert.ToInt32(countCmd.ExecuteScalar());
            }

            var maxPage = Math.Max(1, (int)Math.Ceiling(total / (double)safePageSize));
            if (safePage > maxPage)
            {
                safePage = maxPage;
                offset = (safePage - 1) * safePageSize;
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT id, source_id, name, source_label, file_path, format, size_bytes,
                       content_hash, status, error_message, chunk_count, enabled, pinned, strategy, embedding_model, updated_at
                FROM rag_documents
                {where}
                ORDER BY pinned DESC, updated_at DESC
                LIMIT $limit OFFSET $offset;
                """;
            if (statusParam is not null) cmd.Parameters.AddWithValue("$status", statusParam);
            if (queryParam is not null) cmd.Parameters.AddWithValue("$q", queryParam);
            cmd.Parameters.AddWithValue("$limit", safePageSize);
            cmd.Parameters.AddWithValue("$offset", offset);

            using var reader = cmd.ExecuteReader();
            var list = new List<RagDocumentDto>();
            while (reader.Read()) list.Add(ReadDoc(reader));
            return new PagedDocumentsDto(list, total, safePage, safePageSize);
        }
    }

    public RagDocumentDto? GetDocument(string id)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, source_id, name, source_label, file_path, format, size_bytes,
                       content_hash, status, error_message, chunk_count, enabled, pinned, strategy, embedding_model, updated_at
                FROM rag_documents WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", id);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadDoc(reader) : null;
        }
    }

    public RagDocumentDto? FindByFilePath(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, source_id, name, source_label, file_path, format, size_bytes,
                       content_hash, status, error_message, chunk_count, enabled, pinned, strategy, embedding_model, updated_at
                FROM rag_documents WHERE file_path = $path;
                """;
            cmd.Parameters.AddWithValue("$path", fullPath);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadDoc(reader) : null;
        }
    }

    public RagDocumentDto UpsertDocument(
        string? existingId,
        string? sourceId,
        string name,
        string sourceLabel,
        string? filePath,
        string format,
        long sizeBytes,
        string contentHash,
        string? rawContent,
        string? strategy)
    {
        var id = existingId ?? Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var normalizedPath = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFullPath(filePath);

        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO rag_documents (
                    id, source_id, name, source_label, file_path, format, size_bytes,
                    content_hash, raw_content, status, error_message, chunk_count, enabled, strategy, updated_at
                )
                VALUES (
                    $id, $sourceId, $name, $sourceLabel, $filePath, $format, $sizeBytes,
                    $hash, $raw, 'pending', NULL, 0, 1, $strategy, $now
                )
                ON CONFLICT(id) DO UPDATE SET
                    source_id = COALESCE(excluded.source_id, rag_documents.source_id),
                    name = excluded.name,
                    source_label = excluded.source_label,
                    file_path = COALESCE(excluded.file_path, rag_documents.file_path),
                    format = excluded.format,
                    size_bytes = excluded.size_bytes,
                    content_hash = excluded.content_hash,
                    raw_content = COALESCE(excluded.raw_content, rag_documents.raw_content),
                    status = 'pending',
                    error_message = NULL,
                    strategy = COALESCE(excluded.strategy, rag_documents.strategy),
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$sourceId", (object?)sourceId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$sourceLabel", sourceLabel);
            cmd.Parameters.AddWithValue("$filePath", (object?)normalizedPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$format", format);
            cmd.Parameters.AddWithValue("$sizeBytes", sizeBytes);
            cmd.Parameters.AddWithValue("$hash", contentHash);
            cmd.Parameters.AddWithValue("$raw", (object?)rawContent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$strategy", (object?)strategy ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$now", now);
            cmd.ExecuteNonQuery();

            return GetDocument(id)!;
        }
    }

    public string? GetRawContent(string documentId)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT raw_content FROM rag_documents WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", documentId);
            return cmd.ExecuteScalar() as string;
        }
    }

    public IReadOnlyList<string> ListUnfinishedDocumentIds()
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM rag_documents WHERE status IN ('pending', 'indexing') ORDER BY updated_at ASC;";
            using var reader = cmd.ExecuteReader();
            var ids = new List<string>();
            while (reader.Read()) ids.Add(reader.GetString(0));
            return ids;
        }
    }

    public void MarkIndexing(string documentId)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_documents SET status = 'indexing', error_message = NULL, updated_at = $now WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", documentId);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.ExecuteNonQuery();
        }
    }

    public void SaveDraftChunks(string documentId, IReadOnlyList<ChunkDraft> chunks)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_gate)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            ReplaceChunksLocked(conn, tx, documentId, chunks);

            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = "UPDATE rag_documents SET chunk_count = $cnt, updated_at = $now WHERE id = $id;";
                upd.Parameters.AddWithValue("$cnt", chunks.Count);
                upd.Parameters.AddWithValue("$now", now);
                upd.Parameters.AddWithValue("$id", documentId);
                upd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public void MarkReady(string documentId, IReadOnlyList<ChunkDraft> chunks, string embeddingModel)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_gate)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            ReplaceChunksLocked(conn, tx, documentId, chunks);

            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = """
                    UPDATE rag_documents
                    SET status = 'ready', error_message = NULL, chunk_count = $cnt,
                        embedding_model = $model, updated_at = $now
                    WHERE id = $id;
                    """;
                upd.Parameters.AddWithValue("$cnt", chunks.Count);
                upd.Parameters.AddWithValue("$model", embeddingModel);
                upd.Parameters.AddWithValue("$now", now);
                upd.Parameters.AddWithValue("$id", documentId);
                upd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    private static void ReplaceChunksLocked(
        SqliteConnection conn,
        SqliteTransaction tx,
        string documentId,
        IReadOnlyList<ChunkDraft> chunks)
    {
        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM rag_chunks WHERE document_id = $docId;";
            del.Parameters.AddWithValue("$docId", documentId);
            del.ExecuteNonQuery();
        }

        foreach (var c in chunks)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO rag_chunks (id, document_id, chunk_index, heading_path, content, token_count, enabled)
                VALUES ($id, $docId, $idx, $heading, $content, $tokens, 1);
                """;
            ins.Parameters.AddWithValue("$id", BuildChunkId(documentId, c.ChunkIndex));
            ins.Parameters.AddWithValue("$docId", documentId);
            ins.Parameters.AddWithValue("$idx", c.ChunkIndex);
            ins.Parameters.AddWithValue("$heading", (object?)c.HeadingPath ?? DBNull.Value);
            ins.Parameters.AddWithValue("$content", c.Content);
            ins.Parameters.AddWithValue("$tokens", c.TokenCount);
            ins.ExecuteNonQuery();
        }
    }

    public void MarkError(string documentId, string errorMessage)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_documents SET status = 'error', error_message = $err, updated_at = $now WHERE id = $id;";
            cmd.Parameters.AddWithValue("$err", errorMessage);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$id", documentId);
            cmd.ExecuteNonQuery();
        }
    }

    public bool SetDocumentEnabled(string documentId, bool enabled)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_documents SET enabled = $en, updated_at = $now WHERE id = $id;";
            cmd.Parameters.AddWithValue("$en", enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$id", documentId);
            return cmd.ExecuteNonQuery() > 0;
        }
    }

    public int SetDocumentsEnabled(IReadOnlyList<string> ids, bool enabled)
    {
        if (ids.Count == 0) return 0;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_gate)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            var updated = 0;
            foreach (var id in ids)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE rag_documents SET enabled = $en, updated_at = $now WHERE id = $id;";
                cmd.Parameters.AddWithValue("$en", enabled ? 1 : 0);
                cmd.Parameters.AddWithValue("$now", now);
                cmd.Parameters.AddWithValue("$id", id);
                updated += cmd.ExecuteNonQuery();
            }
            tx.Commit();
            return updated;
        }
    }

    public bool SetDocumentPinned(string documentId, bool pinned)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_documents SET pinned = $pin WHERE id = $id;";
            cmd.Parameters.AddWithValue("$pin", pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", documentId);
            return cmd.ExecuteNonQuery() > 0;
        }
    }

    public void DeleteDocuments(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) return;
        lock (_gate)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            foreach (var id in ids)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM rag_documents WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public IReadOnlyList<RagChunkDto> ListChunks(string documentId)
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, document_id, chunk_index, heading_path, content, token_count, enabled
                FROM rag_chunks
                WHERE document_id = $docId
                ORDER BY chunk_index ASC;
                """;
            cmd.Parameters.AddWithValue("$docId", documentId);
            using var reader = cmd.ExecuteReader();
            var list = new List<RagChunkDto>();
            while (reader.Read())
            {
                list.Add(new RagChunkDto(
                    Id: reader.GetString(0),
                    DocumentId: reader.GetString(1),
                    ChunkIndex: reader.GetInt32(2),
                    HeadingPath: reader.IsDBNull(3) ? null : reader.GetString(3),
                    Content: reader.GetString(4),
                    TokenCount: reader.GetInt32(5),
                    Enabled: reader.GetInt32(6) != 0));
            }
            return list;
        }
    }

    public bool SetChunkEnabled(string chunkId, bool enabled, out string? documentId)
    {
        documentId = null;
        lock (_gate)
        {
            using var conn = Open();
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT document_id FROM rag_chunks WHERE id = $id;";
                sel.Parameters.AddWithValue("$id", chunkId);
                documentId = sel.ExecuteScalar() as string;
            }
            if (documentId is null) return false;

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE rag_chunks SET enabled = $en WHERE id = $id;";
            cmd.Parameters.AddWithValue("$en", enabled ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", chunkId);
            return cmd.ExecuteNonQuery() > 0;
        }
    }

    public RagStatsDto GetStats()
    {
        lock (_gate)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM rag_documents),
                    (SELECT COUNT(*) FROM rag_documents WHERE status = 'ready'),
                    (SELECT COALESCE(SUM(chunk_count), 0) FROM rag_documents WHERE status = 'ready'),
                    (SELECT COUNT(*) FROM rag_sources),
                    (SELECT COALESCE(SUM(size_bytes), 0) FROM rag_documents);
                """;
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return new RagStatsDto(0, 0, 0, 0, 0);
            return new RagStatsDto(
                TotalDocuments: reader.GetInt32(0),
                ReadyDocuments: reader.GetInt32(1),
                TotalChunks: reader.GetInt32(2),
                SourceCount: reader.GetInt32(3),
                TotalBytes: reader.GetInt64(4));
        }
    }

    internal static string BuildChunkId(string documentId, int chunkIndex) => $"{documentId}:{chunkIndex}";

    private static RagDocumentDto ReadDoc(SqliteDataReader r) => new(
        Id: r.GetString(0),
        SourceId: r.IsDBNull(1) ? null : r.GetString(1),
        Name: r.GetString(2),
        SourceLabel: r.GetString(3),
        FilePath: r.IsDBNull(4) ? null : r.GetString(4),
        Format: r.GetString(5),
        SizeBytes: r.GetInt64(6),
        ContentHash: r.GetString(7),
        Status: r.GetString(8),
        ErrorMessage: r.IsDBNull(9) ? null : r.GetString(9),
        ChunkCount: r.GetInt32(10),
        Enabled: r.GetInt32(11) != 0,
        Pinned: r.GetInt32(12) != 0,
        Strategy: r.IsDBNull(13) ? null : r.GetString(13),
        EmbeddingModel: r.IsDBNull(14) ? null : r.GetString(14),
        UpdatedAt: r.GetInt64(15));

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
