using MafService.Infrastructure.MassTransitSB;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL;
using MafService.Worker.MassTransitSB.Consumers;
using MassTransit;
using MassTransit.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MafService.Worker.MassTransitSB.Configurator;

public static class MassTransitConfigurator
{
    /// <summary>
    /// Configures PostgreSQL persistence (with Aspire Npgsql OpenTelemetry tracing enrichment)
    /// and MassTransit v8 RabbitMQ consumers, Saga state machines, and EF Core Outbox/Inbox.
    /// </summary>
    public static IHostApplicationBuilder ConfigureMassTransit(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;

        services.Configure<MassTransitSettings>(configuration.GetSection(MassTransitSettings.Position));
        var settings = configuration.GetSection(MassTransitSettings.Position).Get<MassTransitSettings>() ?? new MassTransitSettings();
        string? aspireRabbitMqConnectionString = configuration.GetConnectionString("rabbitmq");

        services.AddDbContext<GenocsContext>(options =>
            options
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
                .UseNpgsql(
                    configuration.GetConnectionString("DefaultConnection"),
                    b =>
                    {
                        b.MigrationsAssembly("MafService.Infrastructure");
                        b.EnableRetryOnFailure();
                    }));

        // Inject Aspire Npgsql OpenTelemetry tracing, metrics, and health checks
        builder.EnrichNpgsqlDbContext<GenocsContext>();

        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(DiagnosticHeaders.DefaultListenerName));

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();

            // Register cross-process RabbitMQ consumers (and Saga StateMachines here)
            x.AddConsumer<RegistrationCompletedConsumer>();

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

        return builder;
    }
}
