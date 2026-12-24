namespace Maf.Rag.Contracts;

public sealed record ChunkingConfig(
    int ChunkSize,
    int ChunkOverlap,
    string[] Separators,
    string Tokenizer);
