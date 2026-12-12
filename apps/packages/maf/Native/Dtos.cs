using System.Text.Json;
using System.Text.Json.Serialization;
using Maf.Application.Boundaries.ConfigureAIProvider;
using Maf.Application.Boundaries.ConfigureSearchProvider;
using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Maf.Domain.Conversations;

using ConfigureAiPort = Maf.Application.Boundaries.ConfigureAIProvider.IOutputPort;
using ConfigureSearchPort = Maf.Application.Boundaries.ConfigureSearchProvider.IOutputPort;

namespace Maf.Native;

/// <summary>会话用例的结果收集器。和原 SignalR 侧一样，一个作用域一个实例，读完之后由 API 层转发给 JS。</summary>
internal sealed class ConversationPresenter :
    ICreateConversationOutputPort,
    IRenameConversationOutputPort,
    IPinConversationOutputPort,
    IDeleteConversationOutputPort,
    IStartChatTurnOutputPort
{
    public CreateConversationOutput? Created { get; private set; }

    public RenameConversationOutput? Renamed { get; private set; }

    public PinConversationOutput? Pinned { get; private set; }

    public DeleteConversationOutput? Deleted { get; private set; }

    public StartChatTurnOutput? ChatTurn { get; private set; }

    public string? ErrorMessage { get; private set; }

    public void Standard(CreateConversationOutput output) => Created = output;

    public void Standard(RenameConversationOutput output) => Renamed = output;

    public void Standard(PinConversationOutput output) => Pinned = output;

    public void Standard(DeleteConversationOutput output) => Deleted = output;

    public void Standard(StartChatTurnOutput output) => ChatTurn = output;

    public void Error(string message) => ErrorMessage = message;

    public void NotFound(string message) => ErrorMessage = message;
}

internal sealed class SettingsPresenter : ConfigureAiPort, ConfigureSearchPort
{
    public ConfigureAIProviderOutput? Ai { get; private set; }

    public ConfigureSearchProviderOutput? Search { get; private set; }

    public string? ErrorMessage { get; private set; }

    public void Standard(ConfigureAIProviderOutput output) => Ai = output;

    public void Standard(ConfigureSearchProviderOutput output) => Search = output;

    public void Error(string message) => ErrorMessage = message;
}

/// <summary>会话消息，字段与前端既有的 SignalR DTO 一一对应，换传输层时不用改前端模型。</summary>
internal sealed record MessageDto(
    Guid Id,
    int Sequence,
    string Role,
    string Text,
    JsonElement? Steps,
    TokenUsage? Usage,
    DateTime CreatedAt,
    JsonElement? Attachments);

internal sealed record ListConversationsRequest(string? AgentId, Guid? UserId, int? Limit);

internal sealed record GetMessagesRequest(Guid ConversationId, int? Limit);

internal sealed record CreateConversationRequest(string? Title, string? AgentId, string? ModelId);

internal sealed record RenameConversationRequest(Guid ConversationId, string Title);

internal sealed record SetPinnedRequest(Guid ConversationId, bool Pinned);

internal sealed record DeleteConversationRequest(Guid ConversationId);

internal sealed record AttachmentDto(string Name, string MediaType, string DataUrl, long Size);

internal sealed record StartChatRequest(
    Guid ConversationId,
    string Prompt,
    int? MaxRounds,
    int? HistoryWindow,
    [property: JsonPropertyName("__context")] HostContext? Context,
    AttachmentDto[]? Attachments);

internal sealed record StreamRequest(string? StreamId);

internal sealed record ClientToolDeclarationDto(string Name, string Description, JsonElement Parameters);

internal sealed record RegisterToolsRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string? AgentId,
    ClientToolDeclarationDto[]? Declarations);

internal sealed record SubmitToolResultRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string CallId,
    string? Result,
    bool Failed,
    AttachmentDto[]? Attachments);

internal sealed record ConfigureAiRequest(
    string Endpoint,
    string ApiKey,
    string ModelId,
    int? NetworkTimeoutMs);

internal sealed record ConfigureSearchRequest(
    string ProviderId,
    string? ApiKey,
    string? Endpoint,
    int MaxResults);

internal sealed record TakeLogsRequest(long? Since);

/// <summary>
/// 宿主随每次调用附带的上下文：连接归宿主（窗口 id，渲染进程不能自报），
/// 数据目录归宿主（同一个 userData 下所有模块各建各的库）。
/// </summary>
internal sealed record HostContext(string? ConnectionId, string? DataDir);

internal sealed record HostContextEnvelope(
    [property: JsonPropertyName("__context")] HostContext? Context);
