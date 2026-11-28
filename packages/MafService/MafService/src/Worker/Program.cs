using Genocs.Core.Builders;
using Genocs.Logging;
using Genocs.Telemetry;
using MafService.Worker.HealthCheck;
using MafService.Worker.MassTransitSB.Configurator;
using Serilog;

StaticLogger.EnsureInitialized();

var builder = Host.CreateApplicationBuilder(args);

// Add Aspire ServiceDefaults (OpenTelemetry tracing/metrics, service discovery, resilience, default health checks)
builder.AddServiceDefaults();

IGenocsBuilder gnxBuilder = builder.Services
    .AddGenocs(builder.Configuration)
    .AddTelemetry();

// Configure PostgreSQL (with Aspire Npgsql OpenTelemetry Tracing) & Cross-Process MassTransit v8 (RabbitMQ + Outbox/Saga)
builder.ConfigureMassTransit();

// Configure Health Checks
builder.Services.ConfigureHealthChecks(builder.Configuration);

IHost host = builder.Build();

gnxBuilder.Build(host.Services);

await host.RunAsync();

await Log.CloseAndFlushAsync();
