using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.GetCustomerDetails;

public interface IOutputPort : IOutputPort<GetCustomerDetailsOutput>
{
    void NotFound(string message);
}