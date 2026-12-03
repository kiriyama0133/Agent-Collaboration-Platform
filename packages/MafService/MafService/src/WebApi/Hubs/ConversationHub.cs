using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using MafService.Application.Agent;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Mcp;
using MafService.Application.Repositories;
using MafService.Domain.Conversations;
using MafService.WebApi.Errors;
using MassTransit.Mediator;
using Microsoft.AspNetCore.SignalR;

namespace MafService.WebApi.Hubs;

/// <summary>
/// SignalR adapter for conversations. Reads go straight to the Dapper read model,
/// writes are dispatched to Application use cases through <see cref="IScopedMediator"/>,
/// and the assistant reply is streamed back as a structured event stream.
/// </summary>
// Hub 方法名即 SignalR 协议契约，不能加 Async 后缀
[SuppressMessage("Roslynator", "RCS1046:Add suffix 'Async' to asynchronous method name", Justification = "SignalR hub method names are the wire protocol contract.")]
public sealed class ConversationHub(
    IScopedMediator mediator,
    IConversationReadRepository conversationReadRepository,
    IChatTurnRunner turnRunner,
    IClientToolBroker clientToolBroker,
    IMcpPluginRegistry mcpPluginRegistry,
    ConversationHubPresenter presenter,
    ILogger<ConversationHub> logger) : Hub
{
    private const int HistoryWindow = 40;
    private const string ConversationChangedEvent = "ConversationsChanged";

    private readonly IScopedMediator _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
    private readonly IConversationReadRepository _conversationReadRepository = conversationReadRepository ?? throw new ArgumentNullException(nameof(conversationReadRepository));
    private readonly IChatTurnRunner _turnRunner = turnRunner ?? throw new ArgumentNullException(nameof(turnRunner));
    private readonly IClientToolBroker _clientToolBroker = clientToolBroker ?? throw new ArgumentNullException(nameof(clientToolBroker));
    private readonly IMcpPluginRegistry _mcpPluginRegistry = mcpPluginRegistry ?? throw new ArgumentNullException(nameof(mcpPluginRegistry));
    private readonly ConversationHubPresenter _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
    private readonly ILogger<ConversationHub> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("SignalR conversation client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // 连接没了，该连接上报的前端工具全部作废；正在等结果的调用立刻失败，不必挂到超时
        _clientToolBroker.Unregister(Context.ConnectionId);

        if (exception is not null)
        {
            _logger.LogWarning(exception, "SignalR conversation client aborted: {ConnectionId}", Context.ConnectionId);
        }
        else
        {
            _logger.LogInformation("SignalR conversation client disconnected: {ConnectionId}", Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    // 会话列表（Dapper 读侧）；参数必须与前端 invoke 的实参一一对应
    public async Task<IReadOnlyList<ConversationReadModel>> GetConversations(
        string? agentId,
        Guid? userId,
        int limit)
    {
        try
        {
            return await _conversationReadRepository.ListConversationsAsync(
                agentId,
                userId,
                limit,
                Context.ConnectionAborted);
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            _logger.LogError(exception, "Failed to list conversations");
            throw ChatErrorTranslator.ToHubException(exception);
        }
    }

    // 某个会话的历史消息（滑窗查询，返回正序）
    public async Task<IReadOnlyList<ConversationMessageDto>> GetMessages(Guid conversationId, int limit)
    {
        try
        {
            var items = await _conversationReadRepository.GetSlidingWindowItemsAsync(
                conversationId,
                limit <= 0 ? HistoryWindow : limit,
                beforeSequence: null,
                searchKeyword: null,
                cancellationToken: Context.ConnectionAborted);

            return items
                .Select(item => new ConversationMessageDto(
                    item.Id,
                    item.Sequence,
                    item.Role,
                    ConversationContent.ExtractText(item.ContentJson),
                    ConversationContent.ExtractSteps(item.ContentJson),
                    ToUsage(item),
                    item.CreatedAt,
                    ConversationContent.ExtractAttachments(item.ContentJson)))
                .ToList();
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            _logger.LogError(exception, "Failed to load messages of conversation {ConversationId}", conversationId);
            throw ChatErrorTranslator.ToHubException(exception);
        }
    }

    /// <summary>
    /// agentId 决定这条会话归谁：Chat 传 null 走默认 agent，agent 工作区传项目 id，
    /// 这样同一个用户的不同前端各看各的会话列表。
    /// </summary>
    public async Task<Guid> CreateConversation(string title, string? agentId)
    {
        await DispatchAsync(new CreateConversationInput(title, agentId));

        return _presenter.Created?.ConversationId
            ?? throw new HubException(_presenter.ErrorMessage ?? "新建会话失败");
    }

    public async Task<string> RenameConversation(Guid conversationId, string title)
    {
        await DispatchAsync(new RenameConversationInput(conversationId, title));

        return (_presenter.Renamed ?? throw new HubException(_presenter.ErrorMessage ?? "重命名会话失败")).Title;
    }

    public async Task<bool> SetConversationPinned(Guid conversationId, bool pinned)
    {
        await DispatchAsync(new PinConversationInput(conversationId, pinned));

        return (_presenter.Pinned ?? throw new HubException(_presenter.ErrorMessage ?? "更新置顶状态失败")).IsPinned;
    }

    public async Task<bool> DeleteConversation(Guid conversationId)
    {
        await DispatchAsync(new DeleteConversationInput(conversationId));

        return _presenter.Deleted is not null;
    }

    /// <summary>返回启动时从 plugins/mcp 动态加载的全部 MCP 插件描述，供前端 remote-Tools 展示。</summary>
    public IReadOnlyList<McpPluginDescriptor> GetMcpPlugins()
        => _mcpPluginRegistry.Descriptors;

    // 服务端到客户端流：ChannelReader<ChatStreamEvent> 会被 SignalR 拆成 StreamItem 逐个下发
    // maxRounds 由前端按本机设置给（只对 agent 归属生效），null 表示用策略默认值
    // attachments 是这条提问带的图片（粘贴 / 截图），只在内存里活到本轮结束
    // mcpConfigs 是前端随本轮请求传入的临时 MCP 配置，不落库
    public ChannelReader<ChatStreamEvent> StreamChat(
        Guid conversationId,
        string prompt,
        int? maxRounds,
        ChatAttachment[]? attachments,
        McpServerConfigDto[]? mcpConfigs = null)
    {
        // 有界小容量：模型产出快于网络时反压上游，避免整段回复堆在内存里
        var channel = Channel.CreateBounded<ChatStreamEvent>(new BoundedChannelOptions(64)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });

        // ConnectionId 现在就取出来：Hub 方法返回后实例会被释放，后台任务里再读 Context 不可靠
        _ = ProduceChatStreamAsync(
            channel.Writer,
            conversationId,
            prompt,
            attachments ?? [],
            mcpConfigs ?? [],
            maxRounds,
            Context.ConnectionId,
            Context.ConnectionAborted);

        return channel.Reader;
    }

    /// <summary>
    /// 前端连上后上报本端可用的工具声明（名字/描述/Schema）以及它们的归属（agentId）。
    /// 整表替换，重连、换项目即重新同步。只有归属与会话 AgentId 相同的工具才会进入那一轮——
    /// Chat 不注册工具，因此永远看不到文件工具。
    /// </summary>
    public void RegisterClientTools(string? agentId, IReadOnlyList<ClientToolDeclaration>? declarations)
        => _clientToolBroker.Register(Context.ConnectionId, agentId, declarations ?? []);

    /// <summary>
    /// 前端执行完工具后回填结果。callId 必须是模型给的那个，result 无论成败都要回。
    /// <para>
    /// 找不到 pending 时返回 <c>false</c> 而不是抛异常：这一轮可能已经因为重连换号、被取消或超时而作废，
    /// 结果是陈旧回填。抛出去会把一次正常的竞态升级成用户可见的故障，而调用方本来也无事可做。
    /// </para>
    /// </summary>
    public bool SubmitToolResult(string callId, string? result, bool failed, ChatAttachment[]? attachments)
    {
        var accepted = _clientToolBroker.TryComplete(
            Context.ConnectionId,
            callId,
            result ?? string.Empty,
            failed,
            attachments);

        if (!accepted)
        {
            _logger.LogWarning(
                "Dropped stale tool result {CallId} from {ConnectionId}: no pending call (turn cancelled, timed out, or connection replaced by reconnect)",
                callId,
                Context.ConnectionId);
        }

        return accepted;
    }

    private async Task ProduceChatStreamAsync(
        ChannelWriter<ChatStreamEvent> writer,
        Guid conversationId,
        string prompt,
        IReadOnlyList<ChatAttachment> attachments,
        IReadOnlyList<McpServerConfigDto> mcpConfigs,
        int? maxRounds,
        string connectionId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _mediator.Send(new StartChatTurnInput(conversationId, prompt, HistoryWindow, attachments, mcpConfigs), cancellationToken);
            var turn = _presenter.ChatTurn ?? throw new HubException(_presenter.ErrorMessage ?? "无法准备本轮对话");

            await foreach (var streamEvent in _turnRunner.RunAsync(
                turn.ConversationId,
                turn.AgentId,
                turn.ModelId,
                turn.Messages,
                connectionId,
                maxRounds,
                mcpConfigs,
                cancellationToken))
            {
                await writer.WriteAsync(streamEvent, cancellationToken);
            }

            writer.TryComplete();

            // 助手消息落库后 LastSequence / UpdatedAt 变了，通知前端刷新列表
            await Clients.Caller.SendAsync(ConversationChangedEvent, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            writer.TryComplete();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Chat stream failed for conversation {ConversationId}", conversationId);

            // 错误也走事件流：前端把它当成 trace 的一步渲染，不必依赖 SignalR 的异常通道
            var payload = ChatErrorTranslator.Translate(exception);
            writer.TryWrite(ChatStreamEvents.Error(payload.Code, payload.Message));
            writer.TryComplete();
        }
    }

    private async Task DispatchAsync<TInput>(TInput input)
        where TInput : IInputType
    {
        try
        {
            await _mediator.Send(input, Context.ConnectionAborted);
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            _logger.LogError(exception, "Use case {Input} failed", typeof(TInput).Name);
            throw ChatErrorTranslator.ToHubException(exception);
        }
    }

    // 老数据四个列都是 null，序列化成一个全 0 的对象只会误导前端
    private static TokenUsage? ToUsage(ConversationItemReadModel item)
        => item.InputTokens is null && item.OutputTokens is null
            ? null
            : new TokenUsage(
                item.InputTokens ?? 0,
                item.OutputTokens ?? 0,
                item.CachedInputTokens ?? 0,
                item.ReasoningTokens ?? 0);

    private bool IsClientAbort(Exception exception)
        => exception is OperationCanceledException && Context.ConnectionAborted.IsCancellationRequested;
}
