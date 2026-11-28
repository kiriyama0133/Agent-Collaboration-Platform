using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL;
using MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;
using MafService.UnitTests.TestFixtures;
using Microsoft.EntityFrameworkCore;

namespace MafService.UnitTests;

public sealed class TestFixture
{
    public TestFixture()
    {
        PostgreSQLFixture();
    }

    public IEntityFactory EntityFactory { get; private set; } = null!;
    public GenocsContext Context { get; private set; } = null!;
    public IAccountRepository AccountRepository { get; private set; } = null!;
    public ICustomerRepository CustomerRepository { get; private set; } = null!;
    public IConversationRepository ConversationRepository { get; private set; } = null!;
    public IConversationItemRepository ConversationItemRepository { get; private set; } = null!;
    public IConversationReadRepository ConversationReadRepository { get; private set; } = null!;
    public IUnitOfWork UnitOfWork { get; private set; } = null!;
    public IServiceBusClient ServiceBus { get; private set; } = null!;

    private void PostgreSQLFixture()
    {
        var options = new DbContextOptionsBuilder<GenocsContext>()
            .UseInMemoryDatabase(databaseName: $"test_database_{Guid.NewGuid()}")
            .Options;

        Context = new GenocsContext(options);
        AccountRepository = new AccountRepository(Context);
        CustomerRepository = new CustomerRepository(Context);
        ConversationRepository = new ConversationRepository(Context);
        ConversationItemRepository = new ConversationItemRepository(Context);
        ConversationReadRepository = new DapperConversationReadRepository(Context);
        UnitOfWork = new UnitOfWork(Context);
        EntityFactory = new EntityFactory();
        ServiceBus = new FakeServiceBus();
    }

    public static TestFixture Instance { get; } = new TestFixture();
}
