using Maf.Agent.Application.Abstractions.Workflows;

namespace Maf.Agent.Application.Executors.Shared.Contracts;

/// <summary>
/// 跨 Workflow 共享「项目结构与模式收尾审视」执行器的业务输入契约。
/// 完全能力导向，零 MAF / AI SDK 依赖。
/// </summary>
public sealed record ProjectReviewInput(
    string OriginalGoal,
    string ExecutionSummary,
    IReadOnlyList<string> ModifiedFiles,
    int MaxRounds,
    string? McpServerInstructions = null,
    Func<string, bool>? ToolFilter = null) : IInputType;

/// <summary>
/// 跨 Workflow 共享「项目结构与模式收尾审视」执行器的业务输出契约。
/// </summary>
public sealed record ProjectReviewOutput(
    bool Executed,
    string ReviewText) : IOutputType;
