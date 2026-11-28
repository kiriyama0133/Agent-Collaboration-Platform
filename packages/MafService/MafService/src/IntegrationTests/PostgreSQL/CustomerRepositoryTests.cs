using MafService.Domain.Customers;
using MafService.Domain.ValueObjects;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MafService.IntegrationTests.PostgreSQL;

public sealed class CustomerRepositoryTests
{
    private readonly EntityFactory _entityFactory = new();

    [Fact]
    public async Task Add_ChangesDatabaseAsync()
    {
        var customer = _entityFactory.NewCustomer(
            new SSN("8608179992"),
            new Name("Nocco Vincenzo"));

        await using var context = BuildContext();
        await context.Database.EnsureCreatedAsync();

        var repository = new CustomerRepository(context);

        await repository.AddAsync(customer);
        await context.SaveChangesAsync();

        var customers = await context.Customers.ToListAsync();
        Assert.Single(customers);
        Assert.Contains(customers, c => c.Id == customer.Id);
    }

    [Fact]
    public async Task Get_ReturnsCustomerAsync()
    {
        await using var context = BuildContext();
        await context.Database.EnsureCreatedAsync();

        var customer1 = _entityFactory.NewCustomer(
            new SSN("8608179994"),
            new Name("Nocco Roberto"));

        var repository = new CustomerRepository(context);
        await repository.AddAsync(customer1);
        await context.SaveChangesAsync();

        ICustomer? customer2 = await repository.GetAsync(customer1.Id);

        Assert.NotNull(customer2);
    }

    private static GenocsContext BuildContext()
    {
        var options = new DbContextOptionsBuilder<GenocsContext>()
            .UseInMemoryDatabase(databaseName: $"test_database_{Guid.NewGuid()}")
            .Options;

        return new GenocsContext(options);
    }
}
