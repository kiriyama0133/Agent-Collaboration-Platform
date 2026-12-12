using Maf.Application.Boundaries.Conversations;
using Maf.Application.Interfaces;
using Maf.Application.Repositories;
using Maf.Application.Services;

namespace Maf.Application.UseCases;

/// <summary>
/// Write UseCase (EF Core): Soft-deletes a conversation (Status = Deleted, filtered out by the read side).
/// </summary>
public sealed class DeleteConversation(
    IConversationRepository conversationRepository,
    IUnitOfWork unitOfWork,
    IDeleteConversationOutputPort outputHandler)
    : IUseCase<DeleteConversationInput>
{
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IDeleteConversationOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public async Task ExecuteAsync(DeleteConversationInput input, CancellationToken cancellationToken = default)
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

        conversation.SoftDelete();
        await _conversationRepository.UpdateAsync(conversation, cancellationToken);
        await _unitOfWork.SaveAsync(cancellationToken);

        _outputHandler.Standard(new DeleteConversationOutput(conversation.Id));
    }
}
