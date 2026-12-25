namespace Maf.Agent.Application.Abstractions.Workflows;

/// <summary>Workflow 运行期跨节点共享状态 Key 与 Scope 常量，禁止在各 Executor 内硬编码散落字符串。</summary>
public static class WorkflowStateKeys
{
    public const string SharedScope = "workflow";

    public const string PlanProposal = "PlanProposal";
    public const string StudyProposal = "StudyProposal";
    public const string StudyState = "StudyState";
    public const string InterviewSetupProposal = "InterviewSetupProposal";
    public const string InterviewState = "InterviewState";
    public const string ExecutionMetadata = "ExecutionMetadata";
}

/// <summary>
/// 应用层 Workflow 运行期上下文抽象：
/// 隔离业务 Executor 与底层 MAF <c>IWorkflowContext</c>，仅用于跨节点共享可序列化的运行期临时状态。
/// </summary>
public interface IWorkflowExecutionContext
{
    ValueTask SetStateAsync<T>(string key, T value, CancellationToken cancellationToken);
    ValueTask<T?> GetStateAsync<T>(string key, CancellationToken cancellationToken);
}
