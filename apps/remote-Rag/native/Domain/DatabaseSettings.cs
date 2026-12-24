using Maf.Rag.Contracts;

namespace Maf.Rag.Domain;

internal static class DatabaseSettings
{
    private static readonly HashSet<string> ValidEngines = new(StringComparer.OrdinalIgnoreCase)
    {
        "pgvector", "qdrant", "milvus", "chroma", "weaviate", "sqlite_vec"
    };

    public static DatabaseConfig Default() => new(
        Enabled: false,
        Engine: "pgvector",
        Host: "127.0.0.1",
        Port: 5432,
        Database: "postgres",
        Username: "postgres",
        Password: string.Empty,
        HasPassword: false,
        Ssl: false,
        PgvectorEnabled: true,
        HeartbeatIntervalSeconds: 15);

    public static int DefaultPortFor(string engine) => NormalizeEngine(engine) switch
    {
        "pgvector" => 5432,
        "qdrant" => 6333,
        "milvus" => 19530,
        "chroma" => 8000,
        "weaviate" => 8080,
        "sqlite_vec" => 0,
        _ => 5432
    };

    public static string NormalizeEngine(string? rawEngine)
    {
        var key = rawEngine?.Trim().ToLowerInvariant() ?? string.Empty;
        return key switch
        {
            "postgresql" or "postgres" or "pg" => "pgvector",
            "sqlite" => "sqlite_vec",
            _ when ValidEngines.Contains(key) => key,
            _ => "pgvector"
        };
    }

    public static DatabaseConfig Normalize(DatabaseConfig? raw)
    {
        var def = Default();
        if (raw is null) return def;

        var engine = NormalizeEngine(raw.Engine);
        var port = engine == "sqlite_vec"
            ? 0
            : (raw.Port is >= 1 and <= 65535 ? raw.Port : DefaultPortFor(engine));

        var heartbeat = raw.HeartbeatIntervalSeconds <= 0
            ? 0
            : Math.Clamp(raw.HeartbeatIntervalSeconds, 5, 300);

        return new DatabaseConfig(
            Enabled: raw.Enabled,
            Engine: engine,
            Host: Clean(raw.Host, def.Host),
            Port: port,
            Database: Clean(raw.Database, engine == "pgvector" ? "postgres" : "rag_chunks"),
            Username: Clean(raw.Username, engine == "pgvector" ? "postgres" : string.Empty),
            Password: raw.Password?.Trim() ?? string.Empty,
            HasPassword: !string.IsNullOrEmpty(raw.Password?.Trim()) || raw.HasPassword,
            Ssl: raw.Ssl,
            PgvectorEnabled: raw.PgvectorEnabled,
            HeartbeatIntervalSeconds: heartbeat);
    }

    public static DatabaseConfig MergeWithExisting(DatabaseConfig incoming, DatabaseConfig existing)
    {
        var normalized = Normalize(incoming);
        var incomingPassword = incoming.Password?.Trim() ?? string.Empty;
        var hostOrEngineChanged =
            !string.Equals(normalized.Host, existing.Host, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(normalized.Engine, existing.Engine, StringComparison.OrdinalIgnoreCase);

        var resolvedPassword = incomingPassword.Length > 0
            ? incomingPassword
            : (hostOrEngineChanged ? string.Empty : existing.Password);

        return normalized with
        {
            Password = resolvedPassword,
            HasPassword = resolvedPassword.Length > 0
        };
    }

    public static DatabaseConfig Redact(DatabaseConfig config) => config with
    {
        Password = string.Empty,
        HasPassword = !string.IsNullOrEmpty(config.Password)
    };

    public static DatabaseConnectionStatus MakeStatus(
        DatabaseConfig config,
        string state,
        string? serverVersion = null,
        string? pgvectorVersion = null,
        long? latencyMs = null,
        string? error = null) => new(
            State: state,
            Engine: config.Engine,
            Host: config.Host,
            Port: config.Port,
            Database: config.Database,
            ServerVersion: serverVersion,
            PgvectorVersion: pgvectorVersion,
            LatencyMs: latencyMs,
            Error: error,
            CheckedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    private static string Clean(string? value, string fallback)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return fallback;
        return trimmed.Length <= 256 ? trimmed : trimmed[..256];
    }
}
