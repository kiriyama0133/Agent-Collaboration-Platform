using MafService.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MafService.Infrastructure.HealthChecks;

public static class HealthChecksExtensions
{
    public static IServiceCollection AddCustomHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<HealthCheckSettings>(configuration.GetSection(HealthCheckSettings.Position));

        services.AddHealthChecks()
            .AddCheck<ConfigurationHealthCheck>("configuration", tags: ["readiness", "startup"])
            .AddCheck<StartupHealthCheck>("startup", tags: ["readiness", "startup"])
            .AddCheck<MemoryHealthCheck>("memory", tags: ["liveness", "system"]);

        services.Configure<HealthCheckPublisherOptions>(options =>
        {
            var healthCheckSettings = new HealthCheckSettings();
            configuration.GetSection(HealthCheckSettings.Position).Bind(healthCheckSettings);

            options.Delay = TimeSpan.FromSeconds(2);
            options.Period = TimeSpan.FromSeconds(healthCheckSettings.EvaluationTimeInSeconds);
            options.Timeout = TimeSpan.FromSeconds(10);
            options.Predicate = check => check.Tags.Contains("readiness");
        });

        return services;
    }
}
