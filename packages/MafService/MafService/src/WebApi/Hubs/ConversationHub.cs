using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MassTransit.Mediator;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;

namespace MafService.WebApi.Hubs;

/// <summary>
/// SignalR adapter for conversations. Reads go straight to the Dapper read model,
/// writes are dispatched to Application use cases through <see cref="IScopedMediator"/>,
/// and the assistant reply is streamed back with a server-to-client stream.
/// </summary>
// Hub 方法名即 SignalR 协议契约，不能加 Async 后缀
[SuppressMessage("Roslynator", "RCS1046:Add suffix 'Async' to asynchronous method name", Justification = "SignalR hub method names are the wire protocol contract.")]
public sealed class ConversationHub(
    IScopedMediator mediator,
    IConversationReadRepository conversationReadRepository,
    IDynamicChatClient chatClient,
    ConversationHubPresenter presenter,
    ILogger<ConversationHub> logger) : Hub
{
    private const int HistoryWindow = 40;
    private const string ConversationChangedEvent = "ConversationsChanged";

    private readonly IScopedMediator _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
    private readonly IConversationReadRepository _conversationReadRepository = conversationReadRepository ?? throw new ArgumentNullException(nameof(conversationReadRepository));
    private readonly IDynamicChatClient _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
    private readonly ConversationHubPresenter _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
    private readonly ILogger<ConversationHub> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("SignalR conversation client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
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
            throw new HubException($"读取会话列表失败：{Describe(exception)}");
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
                    item.CreatedAt))
                .ToList();
        }
        catch (Exception exception) when (!IsClientAbort(exception))
        {
            _logger.LogError(exception, "Failed to load messages of conversation {ConversationId}", conversationId);
            throw new HubException($"读取会话消息失败：{Describe(exception)}");
        }
    }

    public async Task<Guid> CreateConversation(string title)
    {
        await DispatchAsync(new CreateConversationInput(title));

        return _presenter.Created?.ConversationId
            ?? throw new HubException(_presenter.ErrorMessage ?? "新建会话失败");
    }

    public async Task<string> RenameConversation(Guid conversationId, string title)
    {
        await DispatchAsync(new RenameConversationInput(conversationId, title));

        return (_presenter.Renamed ?? throw new HubException(_presenter.ErrorMessage ?? "重命名会话失败")).Title;
    }

    public async Task<bool> DeleteConversation(Guid conversationId)
    {
        await DispatchAsync(new DeleteConversationInput(conversationId));

        return _presenter.Deleted is not null;
    }

    // 服务端到客户端流：ChannelReader<string> 会被 SignalR 拆成 StreamItem 逐个下发，结束时发 StreamCompletion
    public ChannelReader<string> StreamChat(Guid conversationId, string prompt)
    {
        // 有界小容量：模型产出快于网络时反压上游，避免整段回复堆在内存里
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(64)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });

        _ = ProduceChatStreamAsync(channel.Writer, conversationId, prompt, Context.ConnectionAborted);

        return channel.Reader;
    }

    private async Task ProduceChatStreamAsync(
        ChannelWriter<string> writer,
        Guid conversationId,
        string prompt,
        CancellationToken cancellationToken)
    {
        try
        {
            await _mediator.Send(new StartChatTurnInput(conversationId, prompt, HistoryWindow), cancellationToken);
            var turn = _presenter.ChatTurn ?? throw new HubException(_presenter.ErrorMessage ?? "无法准备本轮对话");

            var messages = turn.Messages
                .Select(message => new ChatMessage(
                    string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                        ? ChatRole.Assistant
                        : ChatRole.User,
                    message.Text))
                .ToList();

            // 自动落库按 ChatOptions.ConversationId 归属，user / assistant 两条 item 会写进同一个会话
            var options = new ChatOptions { ConversationId = conversationId.ToString() };

            await foreach (var update in _chatClient.GetStreamingResponseAsync(messages, options, cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    await writer.WriteAsync(update.Text, cancellationToken);
                }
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
            writer.TryComplete(new HubException($"生成回复失败：{exception.Message}"));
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
            throw new HubException(Describe(exception));
        }
    }

    private bool IsClientAbort(Exception exception)
        => exception is OperationCanceledException && Context.ConnectionAborted.IsCancellationRequested;

    private static string Describe(Exception exception) => exception switch
    {
        DbException => $"数据库不可用，请确认 PostgreSQL 已启动并已应用迁移（{exception.Message}）",
        OperationCanceledException => "数据库响应超时",
        _ => exception.Message
    };
}
