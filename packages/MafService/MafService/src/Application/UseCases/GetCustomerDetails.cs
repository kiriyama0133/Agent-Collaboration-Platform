using MafService.Application.Boundaries.GetCustomerDetails;
using MafService.Application.Interfaces;
using MafService.Application.Repositories;
using MassTransit;

namespace MafService.Application.UseCases;

/// <summary>
/// Read Example (Query): Retrieves customer details and associated accounts.
/// Dispatched in-process via <see cref="MassTransit.Mediator.IScopedMediator"/>.
/// </summary>
public sealed class GetCustomerDetails(
    IOutputPort outputHandler,
    ICustomerRepository customerRepository,
    IAccountRepository accountRepository)
    : IUseCase<GetCustomerDetailsInput>, IConsumer<GetCustomerDetailsInput>
{
    private readonly IOutputPort _outputHandler = outputHandler ?? throw new ArgumentNullException(nameof(outputHandler));
    private readonly ICustomerRepository _customerRepository = customerRepository ?? throw new ArgumentNullException(nameof(customerRepository));
    private readonly IAccountRepository _accountRepository = accountRepository ?? throw new ArgumentNullException(nameof(accountRepository));

    public Task Consume(ConsumeContext<GetCustomerDetailsInput> context)
        => ExecuteAsync(context.Message, context.CancellationToken);

    public async Task ExecuteAsync(GetCustomerDetailsInput input, CancellationToken cancellationToken = default)
    {
        var customer = await _customerRepository.GetAsync(input.CustomerId, cancellationToken);

        if (customer == null)
        {
            _outputHandler.NotFound($"The customer {input.CustomerId} does not exist or is not processed yet.");
            return;
        }

        List<Account> accounts = [];

        foreach (var accountId in customer.Accounts.GetAccountIds())
        {
            var account = await _accountRepository.GetAsync(accountId, cancellationToken);

            if (account != null)
            {
                Account accountOutput = new Account(account);
                accounts.Add(accountOutput);
            }
        }

        GetCustomerDetailsOutput output = new GetCustomerDetailsOutput(customer, accounts);
        _outputHandler.Default(output);
    }
}
