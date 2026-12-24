using Maf.Rag.Contracts;

namespace Maf.Rag.Application.Ports;

internal interface IRagSettingsStore
{
    string DatabasePath { get; }
    void Initialize(string dataDir);

    DatabaseConfig GetDatabaseSecretConfig();
    DatabaseConfig GetDatabaseRedactedConfig();
    DatabaseConfig SaveDatabaseConfig(DatabaseConfig incoming);

    OllamaConfig GetOllamaConfig();
    OllamaConfig SaveOllamaConfig(OllamaConfig incoming);

    ChunkingConfig GetChunkingConfig();
    ChunkingConfig SaveChunkingConfig(ChunkingConfig incoming);
}
