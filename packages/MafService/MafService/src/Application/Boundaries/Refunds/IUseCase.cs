namespace MafService.Application.Boundaries.Refunds;

public interface IUseCase
{
    Task ExecuteAsync(RefundInput refundInput, CancellationToken cancellationToken = default);
}