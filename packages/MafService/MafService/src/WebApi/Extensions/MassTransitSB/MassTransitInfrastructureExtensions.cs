using MafService.Application.Services;
using MafService.Application.UseCases;
using MafService.Infrastructure.MassTransitSB;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL;
using MassTransit;
using MassTransit.Logging;

namespace MafService.WebApi.Extensions.MassTransitSB;

public static class MassTransitInfrastructureExtensions
{
    /// <summary>
    /// Configures in-process communication using MassTransit Mediator (<see cref="MassTransit.Mediator.IScopedMediator"/>).
    /// All application commands, queries, and in-process domain events are dispatched in-memory within the same scope.
    /// </summary>
    public static IServiceCollection AddInProcessMediator(this IServiceCollection services)
    {
        services.AddMediator(cfg =>
        {
            cfg.AddConsumers(typeof(CreateConversation).Assembly);
        });

        return services;
    }

    /// <summary>
    /// Configures cross-process communication using MassTransit v8 + RabbitMQ + PostgreSQL EF Core Transactional Outbox.
    /// Supports both Aspire-injected <c>ConnectionStrings:rabbitmq</c> and standalone <c>MassTransitSettings</c>.
    /// </summary>
    public static IServiceCollection AddCrossProcessMassTransit(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MassTransitSettings>(config.GetSection(MassTransitSettings.Position));
        var settings = config.GetSection(MassTransitSettings.Position).Get<MassTransitSettings>() ?? new MassTransitSettings();
        string? aspireRabbitMqConnectionString = config.GetConnectionString("rabbitmq");

        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(DiagnosticHeaders.DefaultListenerName));

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();

            if (settings.UseOutbox)
            {
                x.AddEntityFrameworkOutbox<GenocsContext>(o =>
                {
                    o.UsePostgres();
                    o.UseBusOutbox();
                });
            }

            if (settings.UseInMemory)
            {
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                x.UsingRabbitMq((context, cfg) =>
                {
                    if (!string.IsNullOrWhiteSpace(aspireRabbitMqConnectionString))
                    {
                        cfg.Host(new Uri(aspireRabbitMqConnectionString));
                    }
                    else
                    {
                        cfg.Host(settings.HostName, settings.Port, settings.VirtualHost, h =>
                        {
                            h.Username(settings.UserName);
                            h.Password(settings.Password);
                        });
                    }

                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        services.AddScoped<IServiceBusClient, MassTransitServiceBusClient>();

        return services;
    }
}
