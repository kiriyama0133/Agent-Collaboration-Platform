using MafService.Application.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MafService.AcceptanceTests.TestHost;

public sealed class AcceptanceWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"acceptance_test_db_{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("UseInMemoryDatabase", "true");
        builder.UseSetting("InMemoryDatabaseName", _dbName);
        builder.UseSetting("MassTransitSettings:UseInMemory", "true");
        builder.UseSetting("MassTransitSettings:UseOutbox", "false");

        builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IServiceBusClient, NoOpServiceBusClient>();
        });
    }

    private sealed class NoOpServiceBusClient : IServiceBusClient
    {
        public Task SendCommandAsync<T>(T command, CancellationToken cancellationToken = default)
            where T : Genocs.Common.CQRS.Commands.ICommand
            => Task.CompletedTask;

        public Task PublishEventAsync<T>(T message, CancellationToken cancellationToken = default)
            where T : Genocs.Common.CQRS.Events.IEvent
            => Task.CompletedTask;
    }
}
