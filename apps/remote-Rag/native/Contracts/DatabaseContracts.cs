namespace Maf.Rag.Contracts;

public sealed record DatabaseConfig(
    bool Enabled,
    string Engine,
    string Host,
    int Port,
    string Database,
    string Username,
    string Password,
    bool HasPassword,
    bool Ssl,
    bool PgvectorEnabled,
    int HeartbeatIntervalSeconds);

public sealed record DatabaseConnectionStatus(
    string State,
    string Engine,
    string? Host,
    int Port,
    string? Database,
    string? ServerVersion,
    string? PgvectorVersion,
    long? LatencyMs,
    string? Error,
    long CheckedAt);
