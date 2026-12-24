using System.Runtime.InteropServices;
using System.Text.Json;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace Maf.Rag.Infrastructure.Persistence;

internal sealed class SqliteRagSettingsStore : IRagSettingsStore
{
    private const string DbConfigKey = "database_config";
    private const string OllamaConfigKey = "ollama_config";
    private const string ChunkingConfigKey = "chunking_config";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static int _resolverRegistered;

    private readonly object _gate = new();
    private string _connectionString = string.Empty;
    private DatabaseConfig _database = DatabaseSettings.Default();
    private OllamaConfig _ollama = OllamaSettings.Default();
    private ChunkingConfig _chunking = ChunkingPolicy.Default();

    public string DatabasePath { get; private set; } = string.Empty;

    public void Initialize(string dataDir)
    {
        RegisterNativeSqliteResolver();
        Batteries_V2.Init();

        var storesDir = Path.Combine(dataDir, "stores");
        Directory.CreateDirectory(storesDir);
        DatabasePath = Path.Combine(storesDir, "rag.db");
        _connectionString = new SqliteConnectionStringBuilder { DataSource = DatabasePath }.ToString();

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS rag_settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        lock (_gate)
        {
            _database = DatabaseSettings.Normalize(ReadSettingLocked<DatabaseConfig>(DbConfigKey));
            _ollama = OllamaSettings.Normalize(ReadSettingLocked<OllamaConfig>(OllamaConfigKey));
            _chunking = ChunkingPolicy.Normalize(ReadSettingLocked<ChunkingConfig>(ChunkingConfigKey));
        }
    }

    public DatabaseConfig GetDatabaseSecretConfig()
    {
        lock (_gate) return _database;
    }

    public DatabaseConfig GetDatabaseRedactedConfig()
    {
        lock (_gate) return DatabaseSettings.Redact(_database);
    }

    public DatabaseConfig SaveDatabaseConfig(DatabaseConfig incoming)
    {
        lock (_gate)
        {
            _database = DatabaseSettings.MergeWithExisting(incoming, _database);
            PersistLocked(DbConfigKey, _database);
            return DatabaseSettings.Redact(_database);
        }
    }

    public OllamaConfig GetOllamaConfig()
    {
        lock (_gate) return _ollama;
    }

    public OllamaConfig SaveOllamaConfig(OllamaConfig incoming)
    {
        lock (_gate)
        {
            _ollama = OllamaSettings.Normalize(incoming);
            PersistLocked(OllamaConfigKey, _ollama);
            return _ollama;
        }
    }

    public ChunkingConfig GetChunkingConfig()
    {
        lock (_gate) return _chunking;
    }

    public ChunkingConfig SaveChunkingConfig(ChunkingConfig incoming)
    {
        lock (_gate)
        {
            _chunking = ChunkingPolicy.Normalize(incoming);
            PersistLocked(ChunkingConfigKey, _chunking);
            return _chunking;
        }
    }

    private T? ReadSettingLocked<T>(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM rag_settings WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        var raw = cmd.ExecuteScalar() as string;
        if (string.IsNullOrWhiteSpace(raw)) return default;

        try
        {
            return JsonSerializer.Deserialize<T>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private void PersistLocked<T>(string key, T payload)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO rag_settings (key, value, updated_at)
            VALUES ($key, $value, $at)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", JsonSerializer.Serialize(payload, JsonOptions));
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static void RegisterNativeSqliteResolver()
    {
        if (Interlocked.Exchange(ref _resolverRegistered, 1) != 0) return;

        var providerAssembly = typeof(SQLitePCL.SQLite3Provider_e_sqlite3).Assembly;
        var baseDir = Path.GetDirectoryName(typeof(SqliteRagSettingsStore).Assembly.Location);
        if (string.IsNullOrEmpty(baseDir)) return;

        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "x64"
        };
        var (rid, fileName) = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? ($"win-{arch}", "e_sqlite3.dll")
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? ($"osx-{arch}", "libe_sqlite3.dylib")
                : ($"linux-{arch}", "libe_sqlite3.so");

        var nativePath = Path.Combine(baseDir, "runtimes", rid, "native", fileName);
        if (!File.Exists(nativePath)) return;

        NativeLibrary.SetDllImportResolver(providerAssembly, (name, _, _) =>
            name.Contains("e_sqlite3", StringComparison.OrdinalIgnoreCase)
            && NativeLibrary.TryLoad(nativePath, out var handle)
                ? handle
                : IntPtr.Zero);
    }
}
