using MafService.Application.Boundaries.Conversations;

namespace MafService.WebApi.Hubs;

// SignalR 侧的 Presenter：只保存用例结果，由 hub 读取后下发，与 MVC 的 IActionResult Presenter 互不影响
public sealed class ConversationHubPresenter :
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
