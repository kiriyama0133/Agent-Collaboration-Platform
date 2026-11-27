using MafService.Contracts.Events;

namespace MafService.Worker.RebusSB.Handlers;

public class RegistrationCompletedHandler(ILogger logger) : Rebus.Handlers.IHandleMessages<RegistrationCompleted>
{
    private readonly ILogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task Handle(RegistrationCompleted message)
    {
        _logger.LogInformation("RegistrationCompleted successfully. CreditId: {0}", message.CreditId);
        await Task.CompletedTask;
    }
}
