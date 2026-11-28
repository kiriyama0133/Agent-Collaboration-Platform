using MafService.Contracts.Events;
using MassTransit;

namespace MafService.Worker.MassTransitSB.Consumers;

/// <summary>
/// Cross-process RabbitMQ Consumer for <see cref="RegistrationCompleted"/> integration events.
/// </summary>
public sealed class RegistrationCompletedConsumer(ILogger<RegistrationCompletedConsumer> logger)
    : IConsumer<RegistrationCompleted>
{
    private readonly ILogger<RegistrationCompletedConsumer> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Task Consume(ConsumeContext<RegistrationCompleted> context)
    {
        _logger.LogInformation(
            "RegistrationCompleted received via RabbitMQ. CustomerId: {CustomerId}, AccountId: {AccountId}, CreditId: {CreditId}",
            context.Message.CustomerId,
            context.Message.AccountId,
            context.Message.CreditId);

        return Task.CompletedTask;
    }
}
