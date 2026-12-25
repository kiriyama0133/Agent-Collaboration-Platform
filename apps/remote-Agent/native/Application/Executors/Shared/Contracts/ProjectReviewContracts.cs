using Maf.Agent.Application.Abstractions.Workflows;

namespace Maf.Agent.Application.Executors.Shared.Contracts;

/// <summary>
/// 跨 Workflow 共享「项目结构与模式收尾审视」执行器的业务输入契约。
/// 完全能力导向，不耦合 Plan / Agent 等具体工作流的专有模型。
/// </summary>
public sealed record ProjectReviewInput(
    string OriginalGoal,
    string ExecutionSummary,
    IReadOnlyList<string> ModifiedFiles,
    IReadOnlyList<IAgentTool> Tools,
    int MaxRounds,
    string? McpServerInstructions = null) : IInputType;

/// <summary>
/// 跨 Workflow 共享「项目结构与模式收尾审视」执行器的业务输出契约。
/// </summary>
public sealed record ProjectReviewOutput(
    bool Executed,
    string ReviewText) : IOutputType;
