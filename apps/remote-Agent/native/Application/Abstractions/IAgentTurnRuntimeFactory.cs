namespace Maf.Agent.Application;

/// <summary>单回合运行期上下文句柄（由基础设施层工厂构建，隐藏 IChatClient / ChatClientAgent / 中间件组装细节）。</summary>
public sealed record AgentTurnRuntime(
    string ModelId,
    AgentTurnState State,
    IAgentRunner AgentRunner,
    string? McpServerInstructions,
    IReadOnlyList<string> AvailableToolNames,
    int SystemAndToolOverheadTokens = 0);

/// <summary>
/// 回合运行期工厂抽象：将 AI Client 创建、工具与 MCP 解析、中间件管道装配完全下沉至 Infrastructure 层，
/// 使 <see cref="AgentTurnRunner"/> 只关注纯应用层回合编排与落库。
/// </summary>
public interface IAgentTurnRuntimeFactory
{
    Task<AgentTurnRuntime> CreateAsync(
        PreparedAgentTurn turn,
        string connectionId,
        int? requestedMaxRounds,
        int? requestedMaxContextTokens,
        IChatEventPublisher eventPublisher,
        CancellationToken cancellationToken);
}
