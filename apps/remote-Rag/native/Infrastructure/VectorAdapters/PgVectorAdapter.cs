using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;
using Npgsql;

namespace Maf.Rag.Infrastructure.VectorAdapters;

/// <summary>
/// PostgreSQL + pgvector 适配器：支持单长连接保活、pgvector 扩展版本探测与事务级向量读写。
/// </summary>
internal sealed class PgVectorAdapter : IVectorDatabaseAdapter
{
    private static readonly Regex PgVersionRegex =
        new(@"PostgreSQL\s+[\d.]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private volatile bool _schemaEnsured;

    public string Engine => "pgvector";
    public bool SupportsPersistentSession => true;

    public async Task<IDatabaseSession> OpenPersistentSessionAsync(DatabaseConfig config, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: false));
        try
        {
            await conn.OpenAsync(ct).ConfigureAwait(false);
            var status = await InspectAsync(conn, config, sw.ElapsedMilliseconds, ct).ConfigureAwait(false);
            return new PgDatabaseSession(conn, status);
        }
        catch
        {
            await conn.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<DatabaseConnectionStatus> ProbeOnceAsync(DatabaseConfig config, CancellationToken ct)
    {
        if (!config.Enabled)
            return DatabaseSettings.MakeStatus(config, "unconfigured");

        var sw = Stopwatch.StartNew();
        await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: false));
        try
        {
            await conn.OpenAsync(ct).ConfigureAwait(false);
            return await InspectAsync(conn, config, sw.ElapsedMilliseconds, ct).ConfigureAwait(false);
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
        await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: true));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await EnsureSchemaAsync(conn, ct).ConfigureAwait(false);

        await using var tx = await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            await using (var del = new NpgsqlCommand("DELETE FROM rag_chunk_vectors WHERE doc_id = @docId", conn, tx))
            {
                del.Parameters.AddWithValue("docId", documentId);
                await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            foreach (var rec in records)
            {
                await using var ins = new NpgsqlCommand("""
                    INSERT INTO rag_chunk_vectors (chunk_id, doc_id, chunk_index, heading_path, content, enabled, dimensions, embedding, updated_at)
                    VALUES (@chunkId, @docId, @chunkIndex, @headingPath, @content, @enabled, @dims, CAST(@vec AS vector), NOW())
                    """, conn, tx);
                ins.Parameters.AddWithValue("chunkId", rec.ChunkId);
                ins.Parameters.AddWithValue("docId", rec.DocumentId);
                ins.Parameters.AddWithValue("chunkIndex", rec.ChunkIndex);
                ins.Parameters.AddWithValue("headingPath", (object?)rec.HeadingPath ?? DBNull.Value);
                ins.Parameters.AddWithValue("content", rec.Content);
                ins.Parameters.AddWithValue("enabled", rec.Enabled);
                ins.Parameters.AddWithValue("dims", dimensions);
                ins.Parameters.AddWithValue("vec", FormatVectorLiteral(rec.Embedding));
                await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    public async Task DeleteDocumentsAsync(DatabaseConfig config, IReadOnlyList<string> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0 || !config.Enabled) return;
        try
        {
            await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: true));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = new NpgsqlCommand("DELETE FROM rag_chunk_vectors WHERE doc_id = ANY(@ids)", conn);
            cmd.Parameters.AddWithValue("ids", documentIds.ToArray());
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch { }
    }

    public async Task SetDocumentEnabledAsync(DatabaseConfig config, string documentId, bool enabled, CancellationToken ct)
    {
        if (!config.Enabled) return;
        try
        {
            await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: true));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = new NpgsqlCommand(
                "UPDATE rag_chunk_vectors SET enabled = @en, updated_at = NOW() WHERE doc_id = @docId", conn);
            cmd.Parameters.AddWithValue("en", enabled);
            cmd.Parameters.AddWithValue("docId", documentId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        catch { }
    }

    public async Task SetChunkEnabledAsync(DatabaseConfig config, string chunkId, bool enabled, CancellationToken ct)
    {
        if (!config.Enabled) return;
        try
        {
            await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: true));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = new NpgsqlCommand(
                "UPDATE rag_chunk_vectors SET enabled = @en, updated_at = NOW() WHERE chunk_id = @chunkId", conn);
            cmd.Parameters.AddWithValue("en", enabled);
            cmd.Parameters.AddWithValue("chunkId", chunkId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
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
        await using var conn = new NpgsqlConnection(BuildConnectionString(config, pooling: true));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await EnsureSchemaAsync(conn, ct).ConfigureAwait(false);

        var hasFilter = documentIds is { Count: > 0 };
        var filterClause = hasFilter ? "AND doc_id = ANY(@docIds)" : string.Empty;

        await using var cmd = new NpgsqlCommand($"""
            SELECT chunk_id, doc_id, chunk_index, heading_path, content,
                   1.0 - (embedding <=> CAST(@vec AS vector)) AS score
            FROM rag_chunk_vectors
            WHERE enabled = TRUE
              AND dimensions = @dims
              {filterClause}
            ORDER BY embedding <=> CAST(@vec AS vector)
            LIMIT @topK
            """, conn);

        cmd.Parameters.AddWithValue("vec", FormatVectorLiteral(queryVector));
        cmd.Parameters.AddWithValue("dims", queryVector.Length);
        cmd.Parameters.AddWithValue("topK", topK);
        if (hasFilter)
            cmd.Parameters.AddWithValue("docIds", documentIds!.ToArray());

        var hits = new List<VectorSearchHit>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var score = reader.IsDBNull(5) ? 0d : reader.GetDouble(5);
            if (score < minScore) continue;
            hits.Add(new VectorSearchHit(
                ChunkId: reader.GetString(0),
                DocumentId: reader.GetString(1),
                ChunkIndex: reader.GetInt32(2),
                HeadingPath: reader.IsDBNull(3) ? null : reader.GetString(3),
                Content: reader.GetString(4),
                Score: Math.Round(score, 4)));
        }
        return hits;
    }

    private async Task EnsureSchemaAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        if (_schemaEnsured) return;

        await using (var ext = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector;", conn))
            await ext.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        await using (var ddl = new NpgsqlCommand("""
            CREATE TABLE IF NOT EXISTS rag_chunk_vectors (
                chunk_id TEXT PRIMARY KEY,
                doc_id TEXT NOT NULL,
                chunk_index INTEGER NOT NULL,
                heading_path TEXT,
                content TEXT NOT NULL,
                enabled BOOLEAN NOT NULL DEFAULT TRUE,
                dimensions INTEGER NOT NULL DEFAULT 0,
                embedding vector NOT NULL,
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE INDEX IF NOT EXISTS idx_rag_chunk_vectors_doc_id ON rag_chunk_vectors (doc_id);
            CREATE INDEX IF NOT EXISTS idx_rag_chunk_vectors_enabled ON rag_chunk_vectors (enabled);
            """, conn))
        {
            await ddl.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        _schemaEnsured = true;
    }

    private static async Task<DatabaseConnectionStatus> InspectAsync(
        NpgsqlConnection conn,
        DatabaseConfig config,
        long latencyMs,
        CancellationToken ct)
    {
        string serverVersion;
        await using (var cmd = new NpgsqlCommand("SELECT version()", conn))
        {
            var raw = (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))?.ToString() ?? string.Empty;
            var m = PgVersionRegex.Match(raw);
            serverVersion = m.Success ? m.Value : (raw.Length > 48 ? raw[..48] : raw);
        }

        string? pgvectorVersion = null;
        try
        {
            await using var extCmd = new NpgsqlCommand(
                "SELECT extversion FROM pg_extension WHERE extname = 'vector'", conn);
            pgvectorVersion = (await extCmd.ExecuteScalarAsync(ct).ConfigureAwait(false))?.ToString();
        }
        catch { }

        var warning = config.PgvectorEnabled && string.IsNullOrEmpty(pgvectorVersion)
            ? "已连接 PostgreSQL，但当前库尚未启用 pgvector 扩展"
            : null;

        return DatabaseSettings.MakeStatus(
            config, "connected", serverVersion, pgvectorVersion, latencyMs, warning);
    }

    private static string BuildConnectionString(DatabaseConfig config, bool pooling) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = config.Host,
            Port = config.Port,
            Database = config.Database,
            Username = config.Username,
            Password = config.Password,
            Timeout = 5,
            CommandTimeout = 30,
            Pooling = pooling,
            KeepAlive = 15,
            SslMode = config.Ssl ? SslMode.Require : SslMode.Prefer
        }.ToString();

    private static string FormatVectorLiteral(float[] values)
    {
        var sb = new StringBuilder(values.Length * 10 + 2);
        sb.Append('[');
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(values[i].ToString("G9", CultureInfo.InvariantCulture));
        }
        sb.Append(']');
        return sb.ToString();
    }

    private sealed class PgDatabaseSession(
        NpgsqlConnection connection,
        DatabaseConnectionStatus initialStatus) : IDatabaseSession
    {
        public DatabaseConnectionStatus InitialStatus => initialStatus;

        public async Task<long> PingAsync(CancellationToken ct)
        {
            if (connection.FullState != ConnectionState.Open)
                throw new InvalidOperationException("数据库长连接已断开");

            var sw = Stopwatch.StartNew();
            await using var cmd = new NpgsqlCommand("SELECT 1", connection);
            await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return sw.ElapsedMilliseconds;
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}
