using MafService.Worker.ExternalServices;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MafService.Worker.HealthCheck;

public static class HealthCheckServicesExtensions
{
    private const string HealthCheckName = "ReadinessLiveness";

    public static IServiceCollection ConfigureHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHealthChecks().AddCheck(
            HealthCheckName,
            () => HealthCheckResult.Healthy("OK"));

        services.AddSingleton<IHealthCheckPublisher, ReadinessLivenessPublisher>();

        return services;
    }
}
