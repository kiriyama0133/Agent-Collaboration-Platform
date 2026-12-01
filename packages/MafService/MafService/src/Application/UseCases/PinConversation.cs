using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Write UseCase (EF Core): pins or unpins a conversation. Ordering itself is done by the read model,
/// this only flips the flag. Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class PinConversation(
    IConversationRepository conversationRepository,
    IUnitOfWork unitOfWork,
    IPinConversationOutputPort outputHandler)
    : IUseCase<PinConversationInput>, IConsumer<PinConversationInput>
{
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IPinConversationOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<PinConversationInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(PinConversationInput input, CancellationToken cancellationToken = default)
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

        conversation.SetPinned(input.Pinned);
        await _conversationRepository.UpdateAsync(conversation, cancellationToken);
        await _unitOfWork.SaveAsync(cancellationToken);

        _outputHandler.Standard(new PinConversationOutput(conversation.Id, conversation.IsPinned));
    }
}
