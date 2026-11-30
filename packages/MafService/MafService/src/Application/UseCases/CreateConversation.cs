using MafService.Application.Boundaries.Conversations;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Write UseCase (EF Core): Creates an empty conversation owned by the current agent.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class CreateConversation(
    IEntityFactory entityFactory,
    IConversationRepository conversationRepository,
    IUnitOfWork unitOfWork,
    IAiProviderSettings providerSettings,
    ICreateConversationOutputPort outputHandler)
    : IUseCase<CreateConversationInput>, IConsumer<CreateConversationInput>
{
    private readonly IEntityFactory _entityFactory = entityFactory ?? throw new ArgumentNullException(nameof(entityFactory));
    private readonly IConversationRepository _conversationRepository = conversationRepository ?? throw new ArgumentNullException(nameof(conversationRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IAiProviderSettings _providerSettings = providerSettings ?? throw new ArgumentNullException(nameof(providerSettings));
    private readonly ICreateConversationOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));

    public Task Consume(ConsumeContext<CreateConversationInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(CreateConversationInput input, CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            _outputHandler.Error("Input is null.");
            return;
        }

        var conversation = _entityFactory.NewConversation(
            input.Title,
            input.AgentId,
            input.ModelId ?? _providerSettings.Current.ModelId,
            input.UserId,
            input.TenantId);

        await _conversationRepository.AddAsync(conversation, cancellationToken);
        await _unitOfWork.SaveAsync(cancellationToken);

        _outputHandler.Standard(new CreateConversationOutput(
            conversation.Id,
            conversation.Title,
            conversation.AgentId,
            conversation.ModelId,
            (int)conversation.Status,
            conversation.LastSequence,
            conversation.CreatedAt,
            conversation.UpdatedAt));
    }
}
