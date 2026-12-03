using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Prepares one chat turn: derives the conversation title from the first prompt, then returns the
/// sliding-window history plus the new user message. The caller streams the model output itself.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class StartChatTurn(
    IConversationRepository conversationRepository,
    IConversationReadRepository conversationReadRepository,
    IUnitOfWork unitOfWork,
    IStartChatTurnOutputPort outputHandler)
    : IUseCase<StartChatTurnInput>, IConsumer<StartChatTurnInput>
{
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IConversationReadRepository _conversationReadRepository = conversationReadRepository ?? throw new ArgumentNullException(nameof(conversationReadRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IStartChatTurnOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<StartChatTurnInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(StartChatTurnInput input, CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            _outputHandler.Error("Input is null.");
            return;
        }

        var conversation = await _conversationRepository.GetAsync(input.ConversationId, cancellationToken);
        if (conversation == null)
        {
            _outputHandler.NotFound($"Conversation {input.ConversationId} was not found.");
            return;
        }

        // 首轮对话才用提问内容替换占位标题
        if (conversation.LastSequence == 0)
        {
            conversation.UpdateTitle(BuildTitle(input.Prompt));
            await _conversationRepository.UpdateAsync(conversation, cancellationToken);
            await _unitOfWork.SaveAsync(cancellationToken);
        }

        var items = await _conversationReadRepository.GetSlidingWindowItemsAsync(
            input.ConversationId,
            input.HistoryWindow,
            beforeSequence: null,
            searchKeyword: null,
            cancellationToken: cancellationToken);

        var messages = items
            .Select(item => new ChatTurnMessage(item.Role, ConversationContent.ExtractText(item.ContentJson)))
            .ToList();

        messages.Add(new ChatTurnMessage("user", input.Prompt, input.Attachments));

        _outputHandler.Standard(new StartChatTurnOutput(
            conversation.Id,
            conversation.Title,
            conversation.AgentId,
            conversation.ModelId,
            messages));
    }

    private static string BuildTitle(string prompt)
    {
        var normalized = string.Join(' ', prompt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 60 ? normalized : string.Concat(normalized.AsSpan(0, 60), "…");
    }
}
