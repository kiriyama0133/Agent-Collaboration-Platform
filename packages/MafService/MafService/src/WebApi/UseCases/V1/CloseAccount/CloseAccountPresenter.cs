using MafService.Application.Boundaries.CloseAccount;
using MafService.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MafService.WebApi.UseCases.V1.CloseAccount;

public sealed class CloseAccountPresenter : IOutputPort<CloseAccountOutput>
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

    public void Default(CloseAccountOutput closeAccountOutput)
    {
        ViewModel = new OkResult();
    }
}