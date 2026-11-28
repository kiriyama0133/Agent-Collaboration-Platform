using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace MafService.WebApi.Extensions.PostgreSQL;

public static class PostgreSQLInfrastructureExtensions
{
    private static readonly Lock MigrationLock = new();

    /// <summary>
    /// Registers PostgreSQL <see cref="GenocsContext"/> and enriches it with Aspire Npgsql OpenTelemetry tracing, metrics, and health checks.
    /// </summary>
    public static IHostApplicationBuilder AddPostgreSQLPersistence(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;

        services.AddScoped<IEntityFactory, EntityFactory>();

        if (configuration.GetValue<bool>("UseInMemoryDatabase"))
        {
            string dbName = configuration["InMemoryDatabaseName"] ?? "MafServiceInMemoryDb";
            services.AddDbContext<GenocsContext>(options =>
                options.UseInMemoryDatabase(dbName));
        }
        else
        {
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
        }

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IConversationItemRepository, ConversationItemRepository>();
        services.AddScoped<IConversationReadRepository, DapperConversationReadRepository>();

        return builder;
    }

    public static IServiceProvider UsePostgreSQLPersistence(this IServiceProvider serviceProvider)
    {
        const int maxAttempts = 5;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var context = scope.ServiceProvider.GetService<GenocsContext>();

                if (context?.Database.IsNpgsql() != true)
                {
                    return serviceProvider;
                }

                lock (MigrationLock)
                {
                    var strategy = context.Database.CreateExecutionStrategy();
                    strategy.Execute(() => context.Database.Migrate());
                }

                if (context.Database.CanConnect())
                {
                    return serviceProvider;
                }
            }
            catch (NpgsqlException) when (attempt < maxAttempts)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(250 * attempt));
            }
        }

        return serviceProvider;
    }
}
