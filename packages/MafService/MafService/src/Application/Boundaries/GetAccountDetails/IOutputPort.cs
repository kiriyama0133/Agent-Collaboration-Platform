using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.GetAccountDetails;

public interface IOutputPort : IOutputPort<GetAccountDetailsOutput>
{
    void NotFound(string message);
}