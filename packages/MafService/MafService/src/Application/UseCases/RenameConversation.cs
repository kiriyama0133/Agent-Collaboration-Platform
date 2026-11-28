using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Write UseCase (EF Core): Renames an existing conversation through the aggregate root.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class RenameConversation(
    IConversationRepository conversationRepository,
    IUnitOfWork unitOfWork,
    IRenameConversationOutputPort outputHandler)
    : IUseCase<RenameConversationInput>, IConsumer<RenameConversationInput>
{
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IRenameConversationOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<RenameConversationInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(RenameConversationInput input, CancellationToken cancellationToken = default)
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

        conversation.UpdateTitle(input.Title);
        await _conversationRepository.UpdateAsync(conversation, cancellationToken);
        await _unitOfWork.SaveAsync(cancellationToken);

        _outputHandler.Standard(new RenameConversationOutput(
            conversation.Id,
            conversation.Title,
            conversation.UpdatedAt));
    }
}
