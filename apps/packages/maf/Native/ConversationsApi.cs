using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Maf.Application.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Native;

/// <summary>
/// 会话的增删改查。读走读模型、写走用例，和原来 Hub 的分工一致，
/// 只是把 SignalR 的返回值换成 JSON 信封。
/// </summary>
[JSExport]
public static class Conversations
{
    private const int DefaultHistoryWindow = 40;

    public static async Task<string> List(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<ListConversationsRequest>(requestJson) ?? new ListConversationsRequest(null, null, null);

            using var scope = MafHost.Services.CreateScope();
            var read = scope.ServiceProvider.GetRequiredService<IConversationReadRepository>();
            var rows = await read.ListConversationsAsync(request.AgentId, request.UserId, request.Limit ?? 50);

            return Json.Ok(rows);
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    public static async Task<string> GetMessages(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<GetMessagesRequest>(requestJson)
                ?? throw new ArgumentException("getMessages 需要 { conversationId }");

            using var scope = MafHost.Services.CreateScope();
            var read = scope.ServiceProvider.GetRequiredService<IConversationReadRepository>();
            var items = await read.GetSlidingWindowItemsAsync(
                request.ConversationId,
                request.Limit is > 0 ? request.Limit.Value : DefaultHistoryWindow,
                beforeSequence: null,
                searchKeyword: null);

            return Json.Ok(items.Select(ToMessage));
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    public static async Task<string> Create(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<CreateConversationRequest>(requestJson) ?? new CreateConversationRequest(null, null, null);

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<ConversationPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<CreateConversationInput>>();

            await useCase.ExecuteAsync(new CreateConversationInput(request.Title, request.AgentId, request.ModelId));

            return presenter.Created is { } created
                ? Json.Ok(new
                {
                    conversationId = created.ConversationId,
                    title = created.Title,
                    agentId = created.AgentId,
                    modelId = created.ModelId,
                    status = created.Status,
                    lastSequence = created.LastSequence,
                    createdAt = created.CreatedAt,
                    updatedAt = created.UpdatedAt
                })
                : Json.Fail("invalid_input", presenter.ErrorMessage ?? "新建会话失败");
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    public static async Task<string> Rename(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<RenameConversationRequest>(requestJson)
                ?? throw new ArgumentException("rename 需要 { conversationId, title }");

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<ConversationPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<RenameConversationInput>>();

            await useCase.ExecuteAsync(new RenameConversationInput(request.ConversationId, request.Title));

            return presenter.Renamed is { } renamed
                ? Json.Ok(new { conversationId = renamed.ConversationId, title = renamed.Title, updatedAt = renamed.UpdatedAt })
                : Json.Fail("not_found", presenter.ErrorMessage ?? "重命名会话失败");
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    public static async Task<string> SetPinned(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<SetPinnedRequest>(requestJson)
                ?? throw new ArgumentException("setPinned 需要 { conversationId, pinned }");

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<ConversationPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<PinConversationInput>>();

            await useCase.ExecuteAsync(new PinConversationInput(request.ConversationId, request.Pinned));

            return presenter.Pinned is { } pinned
                ? Json.Ok(new { conversationId = pinned.ConversationId, isPinned = pinned.IsPinned })
                : Json.Fail("not_found", presenter.ErrorMessage ?? "更新置顶状态失败");
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    public static async Task<string> Remove(string requestJson)
    {
        if (!MafHost.IsInitialized) return Settings.NotInitialized();

        try
        {
            var request = Json.Deserialize<DeleteConversationRequest>(requestJson)
                ?? throw new ArgumentException("delete 需要 { conversationId }");

            using var scope = MafHost.Services.CreateScope();
            var presenter = scope.ServiceProvider.GetRequiredService<ConversationPresenter>();
            var useCase = scope.ServiceProvider.GetRequiredService<IUseCase<DeleteConversationInput>>();

            await useCase.ExecuteAsync(new DeleteConversationInput(request.ConversationId));

            return presenter.Deleted is not null
                ? Json.Ok(new { conversationId = presenter.Deleted.ConversationId })
                : Json.Fail("not_found", presenter.ErrorMessage ?? "删除会话失败");
        }
        catch (Exception exception)
        {
            return Fail(exception);
        }
    }

    /// <summary>ContentJson 里只留了 text/steps/attachments 元信息，图片字节本来就不落库。</summary>
    private static MessageDto ToMessage(ConversationItemReadModel item) => new(
        item.Id,
        item.Sequence,
        item.Role,
        ConversationContent.ExtractText(item.ContentJson),
        ConversationContent.ExtractSteps(item.ContentJson),
        ToUsage(item),
        item.CreatedAt,
        ConversationContent.ExtractAttachments(item.ContentJson));

    // 老数据四个列都是 null，序列化成一个全 0 的对象只会误导前端
    private static Domain.Conversations.TokenUsage? ToUsage(ConversationItemReadModel item)
        => item.InputTokens is null && item.OutputTokens is null
            ? null
            : new Domain.Conversations.TokenUsage(
                item.InputTokens ?? 0,
                item.OutputTokens ?? 0,
                item.CachedInputTokens ?? 0,
                item.ReasoningTokens ?? 0);

    private static string Fail(Exception exception)
    {
        MafLog.Write(LogLevel.Error, "Conversations", $"{exception.GetType().Name}: {exception.Message}", exception);

        var payload = ChatErrorTranslator.Translate(exception);
        return Json.Fail(payload.Code, payload.Message);
    }
}
