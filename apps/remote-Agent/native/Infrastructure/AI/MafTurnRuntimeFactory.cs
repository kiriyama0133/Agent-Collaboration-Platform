using Maf.Agent.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层回合运行期工厂：
/// 集中承担 IChatClient 构建、工具与 MCP 解析、MAF 中间件管道装配和 <see cref="IAgentRunner"/> 构造，
/// 使 <see cref="AgentTurnRunner"/> 彻底与 AI SDK / MAF 隔离。
/// </summary>
public sealed class MafTurnRuntimeFactory(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    IEnumerable<IAgentTool> serverTools,
    IClientToolBroker clientToolBroker,
    IChatMessageContextTrimmer defaultContextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger logger,
    IMcpToolProvider? mcpTools = null) : IAgentTurnRuntimeFactory
{
    private readonly AgentAgentFactory _agentFactory = new(
        serverTools.ToList(),
        clientToolBroker,
        mcpTools,
        defaultContextTrimmer,
        tokenEstimator,
        logger);

    public async Task<AgentTurnRuntime> CreateAsync(
        PreparedAgentTurn turn,
        string connectionId,
        int? requestedMaxRounds,
        int? requestedMaxContextTokens,
        IChatEventPublisher eventPublisher,
        CancellationToken cancellationToken)
    {
        var maxRounds = requestedMaxRounds is > 0
            ? Math.Min(requestedMaxRounds.Value, AgentTurnRunner.MaxRoundsCeiling)
            : AgentTurnRunner.DefaultMaxRounds;

        var config = aiSettings.Current;
        var rawClient = clientProvider.CreateClient(config);
        var adapter = clientProvider.ResolveAdapter(config.Endpoint, config.ModelId);
        var effectiveBudget = requestedMaxContextTokens is > 0
            ? requestedMaxContextTokens
            : adapter.InputTokenBudget is > 0
                ? adapter.InputTokenBudget
                : null;

        var state = new AgentTurnState(adapter, effectiveBudget, maxRounds);
        var capabilities = await _agentFactory.ResolveCapabilitiesAsync(connectionId, turn.ProjectId, cancellationToken);

        ChatClientAgent BuildAgent(
            string name,
            string? instructions,
            Func<string, bool>? toolFilter,
            int rounds,
            IChatMessageContextTrimmer? contextTrimmerOverride = null)
        {
            IReadOnlyList<IAgentTool> activeTools = toolFilter is null
                ? capabilities.Tools
                : capabilities.Tools.Where(t => toolFilter(t.Definition.Name)).ToList();

            return _agentFactory.CreateAgent(
                name,
                instructions,
                rawClient,
                activeTools,
                rounds,
                state,
                eventPublisher,
                contextTrimmerOverride ?? defaultContextTrimmer);
        }

        var overheadTokens = EstimateOverheadTokens(capabilities);

        return new AgentTurnRuntime(
            ModelId: config.ModelId,
            State: state,
            AgentRunner: new MafAgentRunner(BuildAgent),
            McpServerInstructions: capabilities.McpServerInstructions,
            AvailableToolNames: capabilities.Tools.Select(t => t.Definition.Name).ToList(),
            SystemAndToolOverheadTokens: overheadTokens);
    }

    private int EstimateOverheadTokens(ResolvedAgentCapabilities capabilities)
    {
        var tokens = tokenEstimator.EstimateText(capabilities.McpServerInstructions);
        foreach (var tool in capabilities.Tools)
        {
            tokens += tokenEstimator.EstimateText(tool.Definition.Name);
            tokens += tokenEstimator.EstimateText(tool.Definition.Description);
            if (tool.Definition is AIFunction fn)
            {
                tokens += tokenEstimator.EstimateText(fn.JsonSchema.GetRawText());
            }
        }

        return tokens;
    }
}
