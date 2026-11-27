using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain;
using MafService.UnitTests.TestFixtures;
using Microsoft.EntityFrameworkCore;
using MafService.Infrastructure.PersistenceLayer.SQLServer;
using MafService.Infrastructure.PersistenceLayer.SQLServer.Repositories;

namespace MafService.UnitTests;

public sealed class TestFixture
{
    public TestFixture()
    {
        SQLServerFixture();
    }

    public IEntityFactory EntityFactory { get; private set; }
    public GenocsContext Context { get; private set; }
    public IAccountRepository AccountRepository { get; private set; }
    public ICustomerRepository CustomerRepository { get; private set; }
    public IUnitOfWork UnitOfWork { get; private set; }
    public IServiceBusClient ServiceBus { get; private set; }
    private void SQLServerFixture()
    {
        var options = new DbContextOptionsBuilder<GenocsContext>()
            .UseInMemoryDatabase(databaseName: "test_database")
            .Options;

        Context = new GenocsContext(options);
        AccountRepository = new AccountRepository(Context);
        CustomerRepository = new CustomerRepository(Context);
        UnitOfWork = new UnitOfWork(Context);
        EntityFactory = new EntityFactory();
        ServiceBus = new FakeServiceBus();
    }

    public static TestFixture Instance { get; } = new TestFixture();
}
