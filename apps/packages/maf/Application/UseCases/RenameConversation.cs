using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Maf.Application.Repositories;
using Maf.Application.Services;

namespace Maf.Application.UseCases;

/// <summary>
/// Write UseCase (EF Core): Renames an existing conversation through the aggregate root.
/// </summary>
public sealed class RenameConversation(
    IConversationRepository conversationRepository,
    IUnitOfWork unitOfWork,
    IRenameConversationOutputPort outputHandler)
    : IUseCase<RenameConversationInput>
{
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IRenameConversationOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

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
