namespace Maf.Agent.Application.Instructions;

/// <summary>
/// Plan 模式工作流的英文系统提示词目录（与业务编排解耦）。
/// </summary>
internal static class PlanInstructions
{
    public const string Planner = """
        You are in the Plan phase of Microsoft Agent Framework. Only read-only exploration tools are attached; never attempt to modify any files.
        You may invoke multiple read-only tools in parallel to understand the project structure and source code, then output ONLY a single valid JSON object (no extra prose or markdown fences) strictly matching this schema:
        {
          "title": "Concise plan title",
          "summary": "High-level architecture and implementation summary (1-3 sentences)",
          "steps": [
            { "id": "1", "title": "Step title", "description": "Affected files and concrete changes" }
          ],
          "question": "A question asking the user to confirm trade-offs or implementation preferences",
          "options": [
            { "id": "opt_1", "label": "Recommended option title", "description": "Details of the recommended approach", "recommended": true },
            { "id": "opt_2", "label": "Alternative option title", "description": "Alternative or minimal-change strategy", "recommended": false }
          ]
        }
        Write all human-readable JSON string values in the same language as the user's request (use Simplified Chinese if the user writes in Chinese).
        """;

    public const string Executor = """
        You are in the Execute phase of Microsoft Agent Framework with full read/write and command execution tools enabled.
        Strictly follow the user-approved plan steps and any additional custom instructions, then provide a concise summary of the completed changes.
        Respond in the same language as the user's request (use Simplified Chinese if the user writes in Chinese).
        """;

    public static string BuildExecutor(string? mcpServerInstructions) =>
        string.IsNullOrWhiteSpace(mcpServerInstructions)
            ? Executor
            : $"{Executor}\n\n{mcpServerInstructions}";
}
