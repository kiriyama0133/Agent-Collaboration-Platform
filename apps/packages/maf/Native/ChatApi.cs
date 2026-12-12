using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Maf.Application.Agent;
using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Native;

/// <summary>
/// 一轮对话的执行入口。
/// <para>
/// 事件不是「.NET 回调 JS」，而是 JS 轮询 <see cref="Next"/>：JS 值的句柄在回调作用域关闭后失效，
/// 而 .NET 侧的异步续体本来就跑在线程池上，回调过去只会拿到一个已作废的句柄。
/// 反向拉取则每次都在新的回调作用域里创建值，永远合法。
/// </para>
/// </summary>
[JSExport]
public static class Chat
{
    private const int DefaultHistoryWindow = 40;
    private const string DefaultConnectionId = "default";

    private static readonly ConcurrentDictionary<string, StreamHandle> Streams = new();

    public static async Task<string> Start(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        AsyncServiceScope scope;
        try
        {
            var request = Json.Deserialize<StartChatRequest>(requestJson)
                ?? throw new ArgumentException("start 需要 { conversationId, prompt }");

            if (request.ConversationId == Guid.Empty)
            {
                return Json.Fail("invalid_input", "conversationId 不能为空");
            }

            scope = MafHost.Services.CreateAsyncScope();

            var presenter = scope.ServiceProvider.GetRequiredService<ConversationPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<StartChatTurnInput>>();

            await useCase.ExecuteAsync(new StartChatTurnInput(
                request.ConversationId,
                request.Prompt,
                request.HistoryWindow is > 0 ? request.HistoryWindow.Value : DefaultHistoryWindow,
                ToAttachments(request.Attachments)));

            if (presenter.ChatTurn is not { } turn)
            {
                await scope.DisposeAsync();
                return Json.Fail("not_found", presenter.ErrorMessage ?? "无法准备本轮对话");
            }

            var connectionId = string.IsNullOrWhiteSpace(request.Context?.ConnectionId)
                ? DefaultConnectionId
                : request.Context.ConnectionId;

            var runner = scope.ServiceProvider.GetRequiredService<IChatTurnRunner>();
            var handle = new StreamHandle(connectionId);
            var streamId = Guid.NewGuid().ToString("N");
            var maxRounds = request.MaxRounds;

            Streams[streamId] = handle;

            // scope 跟着这一轮流活：runner 是 scoped，回合结束（落库完成）才能释放
            _ = Task.Run(async () =>
            {
                try
                {
                    await foreach (var streamEvent in runner.RunAsync(
                        turn.ConversationId,
                        turn.AgentId,
                        turn.ModelId,
                        turn.Messages,
                        connectionId,
                        maxRounds,
                        handle.Cancellation.Token))
                    {
                        await handle.Events.Writer.WriteAsync(Json.Serialize(streamEvent), handle.Cancellation.Token);
                    }

                    // 助手消息落库后 LastSequence / UpdatedAt 变了，前端据此刷新会话列表
                    await handle.Events.Writer.WriteAsync(ConversationsChangedEvent, handle.Cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    // 前端主动取消，流直接结束
                }
                catch (Exception exception)
                {
                    // 先落日志再翻译：Translate 自己出问题时可不能把原始异常一起吞掉
                    MafLog.Write(LogLevel.Error, "Chat", $"stream {streamId} failed: {exception.GetType().Name}: {exception.Message}", exception);

                    var errorJson = Json.Serialize(ChatStreamEvents.Error("unknown", "本轮对话中断，请稍后重试"));
                    try
                    {
                        var payload = ChatErrorTranslator.Translate(exception);
                        errorJson = Json.Serialize(ChatStreamEvents.Error(payload.Code, payload.Message));
                    }
                    catch (Exception translateError)
                    {
                        MafLog.Write(LogLevel.Error, "Chat", "translate failed: " + translateError.Message, translateError);
                    }

                    handle.Events.Writer.TryWrite(errorJson);
                }
                finally
                {
                    handle.Events.Writer.TryComplete();
                    await scope.DisposeAsync();
                }
            });

            return Json.Ok(new
            {
                streamId,
                conversationId = turn.ConversationId,
                agentId = turn.AgentId,
                modelId = turn.ModelId
            });
        }
        catch (Exception exception)
        {
            var payload = ChatErrorTranslator.Translate(exception);
            return Json.Fail(payload.Code, payload.Message);
        }
    }

    /// <summary>取下一个事件；流结束后返回 null（JS 侧是 undefined）。</summary>
    public static async Task<string?> Next(string requestJson)
    {
        var streamId = Json.Deserialize<StreamRequest>(requestJson)?.StreamId;
        // 这里回的是事件本身，不是信封：参数不对等同于「没有更多事件」，别让调用方去分辨两种形状
        if (string.IsNullOrWhiteSpace(streamId)) return null;
        if (!Streams.TryGetValue(streamId, out var handle)) return null;

        try
        {
            return await handle.Events.Reader.ReadAsync();
        }
        catch (ChannelClosedException)
        {
            return null;
        }
        finally
        {
            if (handle.Events.Reader.Completion.IsCompleted)
            {
                Streams.TryRemove(streamId, out _);
                handle.Dispose();
            }
        }
    }

    public static string Cancel(string requestJson)
    {
        var streamId = Json.Deserialize<StreamRequest>(requestJson)?.StreamId;
        var cancelled = !string.IsNullOrWhiteSpace(streamId) && CancelStream(streamId);

        return Json.Ok(new { cancelled });
    }

    /// <summary>窗口销毁时调用：这一条连接上不再有人接事件，回合继续跑只是烧钱。</summary>
    internal static int ReleaseConnection(string connectionId)
    {
        var released = 0;

        foreach (var (streamId, handle) in Streams)
        {
            if (handle.ConnectionId != connectionId) continue;
            if (CancelStream(streamId)) released++;
        }

        return released;
    }

    private static bool CancelStream(string streamId)
    {
        if (!Streams.TryGetValue(streamId, out var handle)) return false;

        handle.Cancellation.Cancel();
        return true;
    }

    /// <summary>
    /// 整表替换某个连接可用的前端工具。同一条连接上如果同时开着 Chat 和 Agent，
    /// agentId 让两边的工具集互不串味。
    /// </summary>
    public static string RegisterTools(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<RegisterToolsRequest>(requestJson)
                ?? throw new ArgumentException("registerTools 需要 { connectionId, declarations }");

            var declarations = (request.Declarations ?? [])
                .Select(declaration => new ClientToolDeclaration(declaration.Name, declaration.Description, declaration.Parameters))
                .ToList();

            var broker = MafHost.Services.GetRequiredService<IClientToolBroker>();
            broker.Register(request.Context?.ConnectionId ?? DefaultConnectionId, request.AgentId, declarations);

            return Json.Ok(new { count = declarations.Count });
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    /// <summary>
    /// 前端回填工具结果。<c>accepted=false</c> 表示这一轮已经作废（取消/超时/重连换了连接），
    /// 属于正常竞态，不是错误。
    /// </summary>
    public static string SubmitToolResult(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<SubmitToolResultRequest>(requestJson)
                ?? throw new ArgumentException("submitToolResult 需要 { connectionId, callId }");

            var broker = MafHost.Services.GetRequiredService<IClientToolBroker>();
            var accepted = broker.TryComplete(
                request.Context?.ConnectionId ?? DefaultConnectionId,
                request.CallId,
                request.Result ?? string.Empty,
                request.Failed,
                ToAttachments(request.Attachments));

            return Json.Ok(new { accepted });
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    private const string ConversationsChangedEvent = "{\"event\":\"conversations_changed\"}";

    private static IReadOnlyList<ChatAttachment> ToAttachments(AttachmentDto[]? attachments)
        => attachments is not { Length: > 0 }
            ? []
            : attachments.Select(a => new ChatAttachment(a.Name, a.MediaType, a.DataUrl, a.Size)).ToList();

    private static string Fail(Exception exception)
    {
        var payload = ChatErrorTranslator.Translate(exception);
        return Json.Fail(payload.Code, payload.Message);
    }

    private sealed class StreamHandle(string connectionId) : IDisposable
    {
        public string ConnectionId { get; } = connectionId;

        public Channel<string> Events { get; } = Channel.CreateBounded<string>(
            new BoundedChannelOptions(256)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait
            });

        public CancellationTokenSource Cancellation { get; } = new();

        public void Dispose() => Cancellation.Dispose();
    }
}
