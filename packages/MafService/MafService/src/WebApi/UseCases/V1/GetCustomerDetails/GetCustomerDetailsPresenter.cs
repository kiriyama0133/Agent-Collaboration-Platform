using MafService.Application.Boundaries.GetCustomerDetails;
using MafService.WebApi.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MafService.WebApi.UseCases.V1.GetCustomerDetails;

public sealed class GetCustomerDetailsPresenter : IOutputPort
{
    public IActionResult? ViewModel { get; private set; }

    public void Error(string message)
    {
        var problemDetails = new ProblemDetails()
        {
            Title = "An error occurred",
            Detail = message
        };

        ViewModel = new BadRequestObjectResult(problemDetails);
    }

    public void Default(GetCustomerDetailsOutput output)
    {
        List<AccountDetailsModel> accounts = new List<AccountDetailsModel>();

        foreach (var account in output.Accounts)
        {
            List<TransactionModel> transactions = [];

            foreach (var item in account.Transactions)
            {
                var transaction = new TransactionModel(item.Amount, item.Description, item.TransactionDate);
                transactions.Add(transaction);
            }

            accounts.Add(new AccountDetailsModel(account.AccountId, account.CurrentBalance, transactions));
        }

        var response = new GetCustomerDetailsResponse(output.CustomerId, output.SSN, output.Name, accounts);

        ViewModel = new OkObjectResult(response);
    }

    public void NotFound(string message)
    {
        ViewModel = new NotFoundObjectResult(message);
    }
}