using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public sealed class ContextFactory : IDesignTimeDbContextFactory<GenocsContext>
{
    public GenocsContext CreateDbContext(string[] args)
    {
        string? connectionString = ReadDefaultConnectionStringFromAppSettings()
            ?? "Host=localhost;Port=5432;Database=MafService;Username=postgres;Password=postgres";

        var builder = new DbContextOptionsBuilder<GenocsContext>();
        builder.UseNpgsql(connectionString);

        return new GenocsContext(builder.Options);
    }

    private static string? ReadDefaultConnectionStringFromAppSettings()
    {
        var configuration = new ConfigurationBuilder()
            .Build();

        return configuration.GetConnectionString("DefaultConnection");
    }
}
