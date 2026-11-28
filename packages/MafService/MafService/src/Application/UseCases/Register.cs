using MafService.Application.Boundaries.Registers;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Contracts.Events;
using MafService.Domain;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Write Example (Command): Registers a customer with an initial account and deposit.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/> and publishes
/// a cross-process <see cref="RegistrationCompleted"/> event via MassTransit EF Core Outbox.
/// </summary>
public sealed class Register(
    IEntityFactory entityFactory,
    IOutputPort outputHandler,
    ICustomerRepository customerRepository,
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    IServiceBusClient serviceBus)
    : IUseCase<RegisterInput>, IConsumer<RegisterInput>
{
    private readonly IEntityFactory _entityFactory = entityFactory ?? throw new ArgumentNullException(nameof(entityFactory));
    private readonly IOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));
    private readonly ICustomerRepository _customerRepository = customerRepository ?? throw new ArgumentNullException(nameof(customerRepository));
    private readonly IAccountRepository _accountRepository = accountRepository ?? throw new ArgumentNullException(nameof(accountRepository));
    private readonly IUnitOfWork _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IServiceBusClient _serviceBus = serviceBus ?? throw new ArgumentNullException(nameof(serviceBus));

    public Task Consume(ConsumeContext<RegisterInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(RegisterInput input, CancellationToken cancellationToken = default)
    {
        if (input == null)
        {
            _outputHandler.Error("Input is null.");
            return;
        }

        var customer = _entityFactory.NewCustomer(input.SSN, input.Name);
        var account = _entityFactory.NewAccount(customer);

        var credit = account.Deposit(_entityFactory, input.InitialAmount);
        if (credit == null)
        {
            _outputHandler.Error("An error happened when depositing the amount.");
            return;
        }

        customer.Register(account);

        await _customerRepository.AddAsync(customer, cancellationToken);
        await _accountRepository.AddAsync(account, credit, cancellationToken);

        // Publish cross-process event to RabbitMQ (stored in PostgreSQL Outbox transactionally)
        await _serviceBus.PublishEventAsync(
            new RegistrationCompleted
            {
                CustomerId = customer.Id,
                AccountId = account.Id,
                CreditId = credit.Id
            },
            cancellationToken);

        await _unitOfWork.SaveAsync(cancellationToken);

        RegisterOutput output = new RegisterOutput(customer, account);
        _outputHandler.Standard(output);
    }
}
