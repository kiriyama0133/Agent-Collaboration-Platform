using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// maf 自己的库：`<dataDir>/stores/maf.db`。宿主只把数据目录传进来，
/// 打开、建表、事务都在本进程完成——SQL 一旦交给桌面端执行，这套表就不归本模块所有了。
/// </summary>
internal static class SqliteStore
{
    private static readonly Lock Gate = new();

    private static string _connectionString = string.Empty;

    public static string Path { get; private set; } = string.Empty;

    public static void Initialize(string dataDir)
    {
        lock (Gate)
        {
            if (_connectionString.Length > 0) return;

            Path = System.IO.Path.Combine(dataDir, "stores", "maf.db");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = true,
                // 命中的是 busy 重试窗口：WAL 下写写仍可能撞锁，等 10s 比立刻抛错好
                DefaultTimeout = 10
            }.ToString();

            SQLitePCL.Batteries_V2.Init();

            using var connection = Open();
            foreach (var pragma in new[] { "journal_mode = WAL", "foreign_keys = ON", "busy_timeout = 10000" })
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"PRAGMA {pragma}";
                command.ExecuteNonQuery();
            }

            foreach (var ddl in StorageSchema.Ddl)
            {
                using var command = connection.CreateCommand();
                command.CommandText = ddl;
                command.ExecuteNonQuery();
            }
        }
    }

    public static async Task<JsonElement[]> QueryAsync(
        string sql,
        object?[]? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<JsonElement>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(ToJson(reader));
        }

        return [.. rows];
    }

    public static async Task<int> ExecuteAsync(
        string sql,
        object?[]? parameters = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>一轮对话落库：user 项、assistant 项、会话行、last_sequence 必须同生共死。</summary>
    public static async Task<int> TransactionAsync(
        IReadOnlyList<SqlStatement> statements,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var changes = 0;
        foreach (var statement in statements)
        {
            await using var command = Command(connection, statement.Sql, statement.Parameters);
            command.Transaction = transaction;
            changes += await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changes;
    }

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, object?[]? parameters)
    {
        var command = connection.CreateCommand();

        if (parameters is not { Length: > 0 })
        {
            command.CommandText = sql;
            return command;
        }

        // Microsoft.Data.Sqlite 只按名字绑定，SQL 里那些 `?` 必须先变成 @p0、@p1…
        // 双引号内的 `?` 是字面量（ESCAPE 之类），不能替换
        var qualified = new System.Text.StringBuilder(sql.Length + parameters.Length * 3);
        var quoted = false;
        var index = 0;

        foreach (var ch in sql)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
                qualified.Append(ch);
                continue;
            }

            if (ch == '?' && !quoted)
            {
                qualified.Append("@p").Append(index++);
                continue;
            }

            qualified.Append(ch);
        }

        command.CommandText = qualified.ToString();

        for (var i = 0; i < parameters.Length; i++)
        {
            command.Parameters.AddWithValue($"@p{i}", parameters[i] ?? DBNull.Value);
        }

        return command;
    }

    /// <summary>
    /// 行转 JSON：仓储按 camelCase 别名反序列化，经 `Sql.Text` 之类的取值口读列。
    /// 走一遍 JSON 是为了让读侧只有一种行类型，查询和转换不必各写一套。
    /// </summary>
    private static JsonElement ToJson(SqliteDataReader reader)
    {
        var row = new JsonObject();

        for (var index = 0; index < reader.FieldCount; index++)
        {
            row[reader.GetName(index)] = reader.IsDBNull(index)
                ? null
                : reader.GetValue(index) switch
                {
                    long value => JsonValue.Create(value),
                    double value => JsonValue.Create(value),
                    string value => JsonValue.Create(value),
                    byte[] value => JsonValue.Create(Convert.ToBase64String(value)),
                    var value => JsonValue.Create(value.ToString())
                };
        }

        return JsonSerializer.SerializeToElement(row, StorageJson.Options);
    }
}

/// <summary>一条语句：SQL 与已归一化的参数，交给 <see cref="SqliteStore"/> 执行。</summary>
internal readonly record struct SqlStatement(string Sql, object?[]? Parameters);
