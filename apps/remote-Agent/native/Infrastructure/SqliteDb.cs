using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Data.Sqlite;

namespace Maf.Agent.Infrastructure;

public sealed class SqliteSessionStore : ISessionStore
{
    private const int DeletedStatus = (int)SessionStatus.Deleted;
    private static readonly JsonSerializerOptions ContentJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Lock _gate = new();
    private string _connectionString = string.Empty;
    private bool _initialized;

    public string DbPath { get; private set; } = string.Empty;

    public void Initialize(string dataDir)
    {
        lock (_gate)
        {
            if (_initialized) return;
            if (string.IsNullOrWhiteSpace(dataDir))
            {
                throw new InputValidationException("缺少数据目录 dataDir");
            }

            RegisterNativeSqliteResolver();
            SQLitePCL.Batteries_V2.Init();

            var dbPath = Path.Combine(dataDir, "stores", "agent_sessions.db");
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

            var connStr = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = true,
                ForeignKeys = true,
                DefaultTimeout = 10
            }.ToString();

            using var conn = new SqliteConnection(connStr);
            conn.Open();

            ExecutePragma(conn, "journal_mode = WAL");
            ExecutePragma(conn, "busy_timeout = 10000");

            foreach (var ddl in SchemaDdl)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = ddl;
                cmd.ExecuteNonQuery();
            }

            DbPath = dbPath;
            _connectionString = connStr;
            _initialized = true;
        }
    }

    public string? ReadSetting(string key)
    {
        if (!_initialized) return null;
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        ExecutePragma(conn, "busy_timeout = 10000");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM runtime_settings WHERE key = @key LIMIT 1";
        cmd.Parameters.AddWithValue("@key", key);
        return cmd.ExecuteScalar() as string;
    }

    public void WriteSetting(string key, string valueJson)
    {
        if (!_initialized) return;
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        ExecutePragma(conn, "busy_timeout = 10000");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO runtime_settings (key, value_json, updated_at)
            VALUES (@key, @val, @now)
            ON CONFLICT(key) DO UPDATE SET
              value_json = excluded.value_json,
              updated_at = excluded.updated_at
            """;
        cmd.Parameters.AddWithValue("@key", key);
        cmd.Parameters.AddWithValue("@val", valueJson);
        cmd.Parameters.AddWithValue("@now", ToUnixMs(DateTime.UtcNow));
        cmd.ExecuteNonQuery();
    }

    public async Task<string?> GetStudyStateJsonAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        if (!_initialized || conversationId == Guid.Empty) return null;
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT state_json FROM study_states WHERE conversation_id = @cid LIMIT 1";
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        return await cmd.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task SaveStudyStateJsonAsync(Guid conversationId, string stateJson, CancellationToken cancellationToken = default)
    {
        if (!_initialized || conversationId == Guid.Empty) return;
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO study_states (conversation_id, state_json, updated_at)
            VALUES (@cid, @state, @now)
            ON CONFLICT(conversation_id) DO UPDATE SET
              state_json = excluded.state_json,
              updated_at = excluded.updated_at
            """;
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        cmd.Parameters.AddWithValue("@state", stateJson);
        cmd.Parameters.AddWithValue("@now", ToUnixMs(DateTime.UtcNow));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string?> GetInterviewStateJsonAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        if (!_initialized || conversationId == Guid.Empty) return null;
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT state_json FROM interview_states WHERE conversation_id = @cid LIMIT 1";
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        return await cmd.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task SaveInterviewStateJsonAsync(Guid conversationId, string stateJson, CancellationToken cancellationToken = default)
    {
        if (!_initialized || conversationId == Guid.Empty) return;
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO interview_states (conversation_id, state_json, updated_at)
            VALUES (@cid, @state, @now)
            ON CONFLICT(conversation_id) DO UPDATE SET
              state_json = excluded.state_json,
              updated_at = excluded.updated_at
            """;
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        cmd.Parameters.AddWithValue("@state", stateJson);
        cmd.Parameters.AddWithValue("@now", ToUnixMs(DateTime.UtcNow));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<AgentSession?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, project_id, title, model_id, last_sequence, status, is_pinned, created_at, updated_at
            FROM conversations
            WHERE id = @id AND status != @deleted
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString("D"));
        cmd.Parameters.AddWithValue("@deleted", DeletedStatus);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        return new AgentSession(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            (int)reader.GetInt64(4),
            (SessionStatus)reader.GetInt64(5),
            reader.GetInt64(6) != 0,
            FromUnixMs(reader.GetInt64(7)),
            FromUnixMs(reader.GetInt64(8)));
    }

    public async Task<IReadOnlyList<SessionReadModel>> ListAsync(
        string? projectId,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();

        var hasProject = !string.IsNullOrWhiteSpace(projectId);
        cmd.CommandText = hasProject
            ? """
              SELECT id, title, is_pinned, project_id, model_id, last_sequence, status, created_at, updated_at
              FROM conversations
              WHERE status != @deleted AND project_id = @pid
              ORDER BY is_pinned DESC, updated_at DESC
              LIMIT @limit
              """
            : """
              SELECT id, title, is_pinned, project_id, model_id, last_sequence, status, created_at, updated_at
              FROM conversations
              WHERE status != @deleted
              ORDER BY is_pinned DESC, updated_at DESC
              LIMIT @limit
              """;

        cmd.Parameters.AddWithValue("@deleted", DeletedStatus);
        if (hasProject) cmd.Parameters.AddWithValue("@pid", projectId!.Trim());
        cmd.Parameters.AddWithValue("@limit", limit <= 0 ? 50 : limit);

        var rows = new List<SessionReadModel>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new SessionReadModel(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetInt64(2) != 0,
                reader.GetString(3),
                null,
                null,
                reader.GetString(4),
                (int)reader.GetInt64(5),
                (int)reader.GetInt64(6),
                FromUnixMs(reader.GetInt64(7)),
                FromUnixMs(reader.GetInt64(8))));
        }

        return rows;
    }

    public async Task<IReadOnlyList<SessionItemReadModel>> GetMessagesAsync(
        Guid conversationId,
        int limit = 40,
        CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, conversation_id, seq, role, content_json, created_at,
                   input_tokens, output_tokens, cached_input_tokens, reasoning_tokens
            FROM conversation_items
            WHERE conversation_id = @cid
            ORDER BY seq DESC
            LIMIT @limit
            """;
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        cmd.Parameters.AddWithValue("@limit", limit <= 0 ? 40 : limit);

        var items = new List<SessionItemReadModel>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new SessionItemReadModel(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                (int)reader.GetInt64(2),
                reader.GetString(3),
                reader.GetString(4),
                FromUnixMs(reader.GetInt64(5)),
                reader.IsDBNull(6) ? null : (int)reader.GetInt64(6),
                reader.IsDBNull(7) ? null : (int)reader.GetInt64(7),
                reader.IsDBNull(8) ? null : (int)reader.GetInt64(8),
                reader.IsDBNull(9) ? null : (int)reader.GetInt64(9)));
        }

        items.Reverse();
        return items;
    }

    public async Task<IReadOnlyList<SessionItemReadModel>> GetMessagesAfterSequenceAsync(
        Guid conversationId,
        long afterSequence,
        CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, conversation_id, seq, role, content_json, created_at,
                   input_tokens, output_tokens, cached_input_tokens, reasoning_tokens
            FROM conversation_items
            WHERE conversation_id = @cid AND seq > @afterSeq
            ORDER BY seq ASC
            """;
        cmd.Parameters.AddWithValue("@cid", conversationId.ToString("D"));
        cmd.Parameters.AddWithValue("@afterSeq", afterSequence);

        var items = new List<SessionItemReadModel>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new SessionItemReadModel(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                (int)reader.GetInt64(2),
                reader.GetString(3),
                reader.GetString(4),
                FromUnixMs(reader.GetInt64(5)),
                reader.IsDBNull(6) ? null : (int)reader.GetInt64(6),
                reader.IsDBNull(7) ? null : (int)reader.GetInt64(7),
                reader.IsDBNull(8) ? null : (int)reader.GetInt64(8),
                reader.IsDBNull(9) ? null : (int)reader.GetInt64(9)));
        }

        return items;
    }

    public async Task InsertAsync(AgentSession session, CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO conversations (id, project_id, title, model_id, last_sequence, status, is_pinned, created_at, updated_at)
            VALUES (@id, @pid, @title, @model, @seq, @status, @pinned, @created, @updated)
            """;
        cmd.Parameters.AddWithValue("@id", session.Id.ToString("D"));
        cmd.Parameters.AddWithValue("@pid", session.ProjectId);
        cmd.Parameters.AddWithValue("@title", session.Title);
        cmd.Parameters.AddWithValue("@model", session.ModelId);
        cmd.Parameters.AddWithValue("@seq", session.LastSequence);
        cmd.Parameters.AddWithValue("@status", (int)session.Status);
        cmd.Parameters.AddWithValue("@pinned", session.IsPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("@created", ToUnixMs(session.CreatedAt));
        cmd.Parameters.AddWithValue("@updated", ToUnixMs(session.UpdatedAt));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> UpdateTitleAsync(
        Guid id,
        string title,
        bool onlyIfEmptySequence = false,
        CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = onlyIfEmptySequence
            ? "UPDATE conversations SET title = @title WHERE id = @id AND last_sequence = 0 AND status != @deleted"
            : "UPDATE conversations SET title = @title WHERE id = @id AND status != @deleted";
        cmd.Parameters.AddWithValue("@title", title);
        cmd.Parameters.AddWithValue("@id", id.ToString("D"));
        cmd.Parameters.AddWithValue("@deleted", DeletedStatus);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> UpdatePinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE conversations SET is_pinned = @pinned WHERE id = @id AND status != @deleted";
        cmd.Parameters.AddWithValue("@pinned", isPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", id.ToString("D"));
        cmd.Parameters.AddWithValue("@deleted", DeletedStatus);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id, DateTime updatedAt, CancellationToken cancellationToken = default)
    {
        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE conversations SET status = @deleted, updated_at = @updated WHERE id = @id";
        cmd.Parameters.AddWithValue("@deleted", DeletedStatus);
        cmd.Parameters.AddWithValue("@updated", ToUnixMs(updatedAt));
        cmd.Parameters.AddWithValue("@id", id.ToString("D"));
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task PersistTurnAsync(AgentTurnPersistRecord turn, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(turn.UserText) && string.IsNullOrWhiteSpace(turn.AssistantText) && turn.Steps.Count == 0)
        {
            return;
        }

        var now = ToUnixMs(DateTime.UtcNow);
        var cid = turn.ConversationId.ToString("D");

        await using var conn = await OpenConnectionAsync(cancellationToken);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(cancellationToken);

        await using (var upsert = conn.CreateCommand())
        {
            upsert.Transaction = tx;
            upsert.CommandText = """
                INSERT INTO conversations (id, project_id, title, model_id, last_sequence, status, is_pinned, created_at, updated_at)
                VALUES (@id, @pid, @title, @model, 0, 0, 0, @now, @now)
                ON CONFLICT(id) DO UPDATE SET
                  title = CASE WHEN conversations.title IN ('New Conversation', 'Agent 工作区', 'Untitled', '') THEN excluded.title ELSE conversations.title END,
                  model_id = excluded.model_id,
                  updated_at = excluded.updated_at
                WHERE conversations.status != @deleted
                """;
            upsert.Parameters.AddWithValue("@id", cid);
            upsert.Parameters.AddWithValue("@pid", turn.ProjectId);
            upsert.Parameters.AddWithValue("@title", SessionService.DeriveTitle(turn.UserText));
            upsert.Parameters.AddWithValue("@model", turn.ModelId);
            upsert.Parameters.AddWithValue("@now", now);
            upsert.Parameters.AddWithValue("@deleted", DeletedStatus);
            await upsert.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(turn.UserText) || turn.Attachments is { Count: > 0 })
        {
            object userPayload = turn.Attachments is { Count: > 0 }
                ? new
                {
                    type = "message",
                    role = "user",
                    text = turn.UserText,
                    attachments = turn.Attachments.Select(a => new
                    {
                        a.Name,
                        a.MediaType,
                        DataUrl = DataUrlAttachmentCodec.EncodeToDataUrl(a),
                        a.Size
                    })
                }
                : new { type = "message", role = "user", text = turn.UserText };

            await InsertItemAsync(conn, tx, cid, "user", JsonSerializer.Serialize(userPayload, ContentJsonOptions), null, now, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(turn.AssistantText) || turn.Steps.Count > 0)
        {
            object assistantPayload = turn.Steps.Count > 0
                ? new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText, steps = turn.Steps }
                : new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText };

            await InsertItemAsync(conn, tx, cid, "assistant", JsonSerializer.Serialize(assistantPayload, ContentJsonOptions), turn.Usage, now, cancellationToken);
        }

        await using (var sync = conn.CreateCommand())
        {
            sync.Transaction = tx;
            sync.CommandText = """
                UPDATE conversations
                SET last_sequence = COALESCE((SELECT MAX(seq) FROM conversation_items WHERE conversation_id = @cid), 0)
                WHERE id = @cid
                """;
            sync.Parameters.AddWithValue("@cid", cid);
            await sync.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
    }

    private static async Task InsertItemAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string conversationId,
        string role,
        string contentJson,
        TokenUsage? usage,
        long createdAtMs,
        CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO conversation_items
              (id, conversation_id, seq, role, content_json, created_at,
               input_tokens, output_tokens, cached_input_tokens, reasoning_tokens)
            SELECT @id, @cid, COALESCE((SELECT MAX(seq) FROM conversation_items WHERE conversation_id = @cid), 0) + 1,
                   @role, @content, @created, @inTok, @outTok, @cacheTok, @reasonTok
            """;
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("D"));
        cmd.Parameters.AddWithValue("@cid", conversationId);
        cmd.Parameters.AddWithValue("@role", role);
        cmd.Parameters.AddWithValue("@content", contentJson);
        cmd.Parameters.AddWithValue("@created", createdAtMs);
        cmd.Parameters.AddWithValue("@inTok", (object?)usage?.InputTokens ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@outTok", (object?)usage?.OutputTokens ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@cacheTok", (object?)usage?.CachedInputTokens ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@reasonTok", (object?)usage?.ReasoningTokens ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    internal async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            throw new InvalidOperationException("Agent 数据库尚未初始化，请先调用 Host.init");
        }

        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        ExecutePragma(conn, "busy_timeout = 10000");
        return conn;
    }

    private static void ExecutePragma(SqliteConnection conn, string pragma)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA {pragma}";
        cmd.ExecuteNonQuery();
    }

    private static long ToUnixMs(DateTime utc)
        => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    private static DateTime FromUnixMs(long ms)
        => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

    private static void RegisterNativeSqliteResolver()
    {
        var baseDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        if (string.IsNullOrEmpty(baseDir)) return;

        var providerAssembly = typeof(SQLitePCL.SQLite3Provider_e_sqlite3).Assembly;
        try
        {
            NativeLibrary.SetDllImportResolver(providerAssembly, (libraryName, _, _) =>
            {
                if (!string.Equals(libraryName, "e_sqlite3", StringComparison.OrdinalIgnoreCase))
                {
                    return IntPtr.Zero;
                }

                var (rid, fileName) = ResolvePlatformNativeAsset();
                string[] candidates =
                [
                    Path.Combine(baseDir, fileName),
                    Path.Combine(baseDir, "runtimes", rid, "native", fileName)
                ];

                foreach (var path in candidates)
                {
                    if (File.Exists(path) && NativeLibrary.TryLoad(path, out var handle))
                    {
                        return handle;
                    }
                }

                return IntPtr.Zero;
            });
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static (string Rid, string FileName) ResolvePlatformNativeAsset()
    {
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "x64"
        };

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return ($"win-{arch}", "e_sqlite3.dll");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return ($"osx-{arch}", "libe_sqlite3.dylib");
        return ($"linux-{arch}", "libe_sqlite3.so");
    }

    private static readonly string[] SchemaDdl =
    [
        """
        CREATE TABLE IF NOT EXISTS conversations (
          id TEXT PRIMARY KEY NOT NULL,
          project_id TEXT NOT NULL,
          title TEXT NOT NULL,
          model_id TEXT NOT NULL,
          last_sequence INTEGER NOT NULL DEFAULT 0,
          status INTEGER NOT NULL DEFAULT 0,
          is_pinned INTEGER NOT NULL DEFAULT 0,
          created_at INTEGER NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """,
        "CREATE INDEX IF NOT EXISTS ix_agent_conversations_project ON conversations (project_id, is_pinned DESC, updated_at DESC)",
        """
        CREATE TABLE IF NOT EXISTS conversation_items (
          id TEXT PRIMARY KEY NOT NULL,
          conversation_id TEXT NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
          seq INTEGER NOT NULL,
          role TEXT NOT NULL,
          content_json TEXT NOT NULL,
          created_at INTEGER NOT NULL,
          input_tokens INTEGER,
          output_tokens INTEGER,
          cached_input_tokens INTEGER,
          reasoning_tokens INTEGER
        )
        """,
        "CREATE UNIQUE INDEX IF NOT EXISTS ix_agent_items_seq ON conversation_items (conversation_id, seq)",
        """
        CREATE TABLE IF NOT EXISTS runtime_settings (
          key TEXT PRIMARY KEY NOT NULL,
          value_json TEXT NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS study_states (
          conversation_id TEXT PRIMARY KEY NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
          state_json TEXT NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS interview_states (
          conversation_id TEXT PRIMARY KEY NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
          state_json TEXT NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS conversation_summaries (
          id TEXT PRIMARY KEY NOT NULL,
          session_id TEXT NOT NULL UNIQUE REFERENCES conversations(id) ON DELETE CASCADE,
          content TEXT NOT NULL,
          through_sequence INTEGER NOT NULL,
          version INTEGER NOT NULL DEFAULT 1,
          model_id TEXT,
          estimated_tokens INTEGER,
          created_at INTEGER NOT NULL,
          updated_at INTEGER NOT NULL
        )
        """
    ];
}
