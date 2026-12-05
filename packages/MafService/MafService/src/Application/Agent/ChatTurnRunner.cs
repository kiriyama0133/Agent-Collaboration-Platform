using System.Diagnostics;
using System.Runtime.CompilerServices;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Mcp;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using MafService.Domain.Conversations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace MafService.Application.Agent;

/// <summary>
/// 一个回合的编排：装配模型与工具 → 跑回合循环 → 收尾事件 → 落库。
/// 具体机制都在 Turns/ 下：策略(<see cref="TurnPolicy"/>)、单轮流(<see cref="TurnStreamReader"/>)、
/// 工具执行(<see cref="ToolCallExecutor"/>)、状态(<see cref="TurnTranscript"/>)。
/// </summary>
public sealed class ChatTurnRunner(
    IAPIProviderFactory providerFactory,
    IAiProviderSettings providerSettings,
    IConversationTurnWriter turnWriter,
    IChatProviderAdapterResolver adapterResolver,
    IEnumerable<IChatTool> tools,
    IClientToolBroker clientToolBroker,
    IMcpToolResolver mcpToolResolver,
    ILogger<ChatTurnRunner> logger) : IChatTurnRunner
{
    private readonly IAPIProviderFactory _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));
    private readonly IAiProviderSettings _providerSettings = providerSettings ?? throw new ArgumentNullException(nameof(providerSettings));
    private readonly IConversationTurnWriter _turnWriter = turnWriter ?? throw new ArgumentNullException(nameof(turnWriter));
    private readonly IChatProviderAdapterResolver _adapterResolver = adapterResolver ?? throw new ArgumentNullException(nameof(adapterResolver));
    private readonly IReadOnlyList<IChatTool> _serverTools = tools?.ToList() ?? throw new ArgumentNullException(nameof(tools));
    private readonly IClientToolBroker _clientTools = clientToolBroker ?? throw new ArgumentNullException(nameof(clientToolBroker));
    private readonly IMcpToolResolver _mcpToolResolver = mcpToolResolver ?? throw new ArgumentNullException(nameof(mcpToolResolver));
    private readonly ILogger<ChatTurnRunner> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        Guid conversationId,
        string agentId,
        string modelId,
        IReadOnlyList<ChatTurnMessage> messages,
        string connectionId,
        int? maxRounds = null,
        IReadOnlyList<McpServerConfigDto>? mcpConfigs = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var policy = TurnPolicy.For(agentId, maxRounds);
        var setup = await PrepareAsync(conversationId, agentId, modelId, messages, connectionId, policy, mcpConfigs, cancellationToken);

        yield return ChatStreamEvents.TurnStarted(
            setup.Model,
            setup.EstimatedTokens,
            setup.Adapter.InputTokenBudget,
            setup.DroppedMessages);

        var stopwatch = Stopwatch.StartNew();

        await foreach (var streamEvent in RunRoundsAsync(setup, policy, conversationId, cancellationToken))
        {
            yield return streamEvent;
        }

        stopwatch.Stop();
        yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);

        await PersistAsync(conversationId, agentId, setup, messages, cancellationToken);
    }

    /// <summary>装配：模型、客户端、adapter、本轮可见的工具（含临时 MCP）、预算裁剪后的首轮上下文。</summary>
    private async Task<TurnSetup> PrepareAsync(
        Guid conversationId,
        string agentId,
        string modelId,
        IReadOnlyList<ChatTurnMessage> messages,
        string connectionId,
        TurnPolicy policy,
        IReadOnlyList<McpServerConfigDto>? mcpConfigs,
        CancellationToken cancellationToken)
    {
        var config = _providerSettings.Current;
        var model = string.IsNullOrWhiteSpace(modelId) ? config.ModelId : modelId;

        // 每轮现建客户端：配置改了下一条消息就生效，也没有「热替换踩到正在跑的流」这种事；连接池全进程共用一条，客户端本身没有独占资源
        var client = CreateClient(config, model);
        var adapter = _adapterResolver.Resolve(config.Endpoint, model);
        var tools = await ResolveToolsAsync(connectionId, agentId, policy.AllowClientTools, mcpConfigs, cancellationToken);
        var options = BuildOptions(adapter, tools);
        var trimmed = TrimToBudget(BuildMessages(messages, adapter.SupportsImageInput), adapter.InputTokenBudget, conversationId, "history");

        return new TurnSetup(
            model,
            config,
            client,
            adapter,
            tools,
            options,
            new TurnTranscript(trimmed.Messages),
            trimmed.EstimatedTokens,
            trimmed.DroppedMessages);
    }

    /// <summary>回合循环：每轮一次模型请求，模型要工具就跑一轮工具再回到模型，直到它给出答案或触到上限。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> RunRoundsAsync(
        TurnSetup setup,
        TurnPolicy policy,
        Guid conversationId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var transcript = setup.Transcript;

        for (var round = 0; round < policy.MaxRounds; round++)
        {
            var estimatedTokens = TokenEstimator.Estimate(transcript.Messages);

            // 预算是硬闸：宁可这一轮什么都不发，也不能把超额的上下文送出去计费
            if (estimatedTokens > setup.Adapter.InputTokenBudget)
            {
                yield return ChatStreamEvents.Error(
                    "context_budget_exceeded",
                    $"本轮上下文约 {estimatedTokens} token，超出 {setup.Adapter.InputTokenBudget} 的预算上限");
                yield break;
            }

            await foreach (var streamEvent in TurnStreamReader.ReadAsync(
                setup.Client, transcript, setup.Options, round, cancellationToken))
            {
                yield return streamEvent;
            }

            if (transcript.Calls.Count == 0)
            {
                yield break;
            }

            await foreach (var streamEvent in RunToolPhaseAsync(
                transcript, setup, conversationId, round, policy.MaxRounds, cancellationToken))
            {
                yield return streamEvent;
            }

            // 「一轮全是失败」才算空转：同轮里只要有一个工具成功，模型就拿到了新信息，值得继续
            transcript.IdleRounds = transcript.FailedCalls > 0 && transcript.SucceededCalls == 0
                ? transcript.IdleRounds + 1
                : 0;

            if (policy.MaxIdleRounds > 0 && transcript.IdleRounds >= policy.MaxIdleRounds)
            {
                _logger.LogWarning(
                    "Conversation {ConversationId} aborted after {IdleRounds} consecutive rounds without a successful tool call",
                    conversationId,
                    transcript.IdleRounds);

                yield return ChatStreamEvents.Error(
                    "tool_stuck",
                    $"连续 {policy.MaxIdleRounds} 轮工具全部失败，本轮中止。可以换个说法重试，或把任务拆小一点");
                yield break;
            }
        }

        // 轮数用完模型还在要工具：不告知的话前端会把半截答案当成说完了
        _logger.LogWarning(
            "Conversation {ConversationId} hit the {MaxRounds}-round tool limit",
            conversationId,
            policy.MaxRounds);

        yield return ChatStreamEvents.Error(
            "tool_round_limit_reached",
            $"工具调用已达 {policy.MaxRounds} 轮上限，本轮中止。可以让模型换个做法，或把任务拆小一点");
    }

    /// <summary>工具回合：回填模型的请求、执行、把结果收进上下文，再按预算收一次历史。</summary>
    private async IAsyncEnumerable<ChatStreamEvent> RunToolPhaseAsync(
        TurnTranscript transcript,
        TurnSetup setup,
        Guid conversationId,
        int round,
        int maxRounds,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // 模型的工具请求必须回填进上下文，否则下一轮它不知道自己在等哪些结果
        transcript.Messages.Add(new ChatMessage(ChatRole.Assistant, BuildAssistantEcho(transcript, setup.Adapter)));

        await foreach (var streamEvent in ToolCallExecutor.ExecuteAsync(
            transcript, setup.Tools, setup.Adapter.SupportsImageInput, _logger, cancellationToken))
        {
            yield return streamEvent;
        }

        // 工具结果把上下文撑起来了，下一轮发请求前再按预算收一次（最后一组永远保留，配对不会断）
        var next = TrimToBudget(
            transcript.Messages,
            setup.Adapter.InputTokenBudget,
            conversationId,
            $"round {round + 1}/{maxRounds}");

        transcript.Replace(next.Messages);
    }

    private async Task PersistAsync(
        Guid conversationId,
        string agentId,
        TurnSetup setup,
        IReadOnlyList<ChatTurnMessage> messages,
        CancellationToken cancellationToken)
    {
        // 端点在流里不回 usage 时这四项全是 0，靠这行就能判断「追踪不生效」是没数据还是没接上
        _logger.LogInformation(
            "Chat turn finished for {ConversationId}: input={InputTokens} output={OutputTokens} cached={CachedInputTokens} reasoning={ReasoningTokens}",
            conversationId,
            setup.Transcript.Usage.InputTokens,
            setup.Transcript.Usage.OutputTokens,
            setup.Transcript.Usage.CachedInputTokens,
            setup.Transcript.Usage.ReasoningTokens);

        var question = messages.LastOrDefault(message =>
            string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase));

        await _turnWriter.PersistTurnAsync(
            new ChatTurnRecord(
                conversationId,
                agentId,
                setup.Model,
                setup.Config.Endpoint,
                question?.Text ?? string.Empty,
                setup.Transcript.Answer.ToString(),
                setup.Transcript.Steps,
                setup.Transcript.Usage.IsEmpty ? null : setup.Transcript.Usage,
                question?.Attachments),
            cancellationToken);
    }

    private IChatClient CreateClient(CustomOpenAIConfig config, string model)
        => _providerFactory.CreateCustomOpenAICompatibleClient(new CustomOpenAIConfig
        {
            Endpoint = config.Endpoint,
            ApiKey = config.ApiKey,
            ModelId = model,
            NetworkTimeout = config.NetworkTimeout
        });

    /// <summary>本轮可见工具：服务端工具 + 按本轮配置动态解析的 MCP 工具 + 前端工具（归属一致）。</summary>
    private async Task<IReadOnlyList<IChatTool>> ResolveToolsAsync(
        string connectionId,
        string agentId,
        bool allowClientTools,
        IReadOnlyList<McpServerConfigDto>? mcpConfigs,
        CancellationToken cancellationToken)
    {
        var clientTools = allowClientTools ? _clientTools.Resolve(connectionId, agentId) : [];
        var mcpTools = mcpConfigs is { Count: > 0 }
            ? await _mcpToolResolver.ResolveAsync(mcpConfigs, cancellationToken)
            : [];

        return _serverTools
            .Where(tool => tool.IsAvailable)
            .Concat(mcpTools)
            .Concat(clientTools)
            .ToList();
    }

    private static ChatOptions BuildOptions(IChatProviderAdapter adapter, IReadOnlyList<IChatTool> tools)
        => new()
        {
            MaxOutputTokens = adapter.MaxOutputTokens,
            Tools = tools.Count > 0 ? tools.Select(tool => tool.Definition).ToList() : null
        };

    /// <summary>按预算裁一次上下文，顺带记一条日志——裁掉了多少是排查「模型突然忘事」的第一手信息。</summary>
    private TrimmedContext TrimToBudget(List<ChatMessage> messages, int budgetTokens, Guid conversationId, string stage)
    {
        var trimmed = ChatContextWindow.Trim(messages, budgetTokens);

        if (trimmed.DroppedMessages > 0)
        {
            _logger.LogInformation(
                "Trimmed {Dropped} messages ({Stage}) for conversation {ConversationId}",
                trimmed.DroppedMessages,
                stage,
                conversationId);
        }

        return trimmed;
    }

    private static List<ChatMessage> BuildMessages(IReadOnlyList<ChatTurnMessage> messages, bool supportsImageInput)
        => messages
            .Select(message => new ChatMessage(
                string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                    ? ChatRole.Assistant
                    : ChatRole.User,
                BuildContents(message, supportsImageInput)))
            .ToList();

    /// <summary>
    /// 用户消息的正文加图片。data URL 必须先解码成字节再交给 <see cref="DataContent"/>：
    /// 把字符串整个塞进去，端点只会把它当一段文本，模型看到的就是一堆 base64。
    /// </summary>
    private static List<AIContent> BuildContents(ChatTurnMessage message, bool supportsImageInput)
    {
        var contents = new List<AIContent>(1 + (message.Attachments?.Count ?? 0));

        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            contents.Add(new TextContent(message.Text));
        }

        if (supportsImageInput)
        {
            foreach (var attachment in message.Attachments ?? [])
            {
                if (attachment.TryDecode() is { Length: > 0 } bytes)
                {
                    contents.Add(new DataContent(bytes, attachment.MediaType));
                }
            }
        }
        else if (message.Attachments is { Count: > 0 } && contents.Count == 0)
        {
            contents.Add(new TextContent("[用户附带了图片，但当前模型不支持多模态图片输入]"));
        }

        return contents;
    }

    /// <summary>
    /// 思考块要不要回填由 provider 决定。要回填时必须用原始对象——它带着 provider 生成的签名，
    /// 重新拼一个 <see cref="TextReasoningContent"/> 会丢掉 ProtectedData，下一轮直接 400.
    /// </summary>
    private static List<AIContent> BuildAssistantEcho(TurnTranscript transcript, IChatProviderAdapter adapter)
    {
        var contents = new List<AIContent>(transcript.Calls.Count + transcript.Reasoning.Count);

        if (adapter.RequiresReasoningEcho)
        {
            contents.AddRange(transcript.Reasoning);
        }

        contents.AddRange(transcript.Calls);
        return contents;
    }

    /// <summary>一次回合装配出来的东西，只在 <see cref="RunAsync"/> 内部流转。</summary>
    private sealed record TurnSetup(
        string Model,
        CustomOpenAIConfig Config,
        IChatClient Client,
        IChatProviderAdapter Adapter,
        IReadOnlyList<IChatTool> Tools,
        ChatOptions Options,
        TurnTranscript Transcript,
        int EstimatedTokens,
        int DroppedMessages);
}
