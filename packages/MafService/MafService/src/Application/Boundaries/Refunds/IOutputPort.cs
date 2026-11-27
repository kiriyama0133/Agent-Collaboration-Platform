using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Refunds;

public interface IOutputPort : IErrorHandler
{
    void Default(RefundOutput refundOutput);
}