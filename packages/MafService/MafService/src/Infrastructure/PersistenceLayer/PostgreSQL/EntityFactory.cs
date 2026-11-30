using MafService.Domain;
using MafService.Domain.Accounts;
using MafService.Domain.Conversations;
using MafService.Domain.Customers;
using MafService.Domain.ValueObjects;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public sealed class EntityFactory : IEntityFactory
{
    public IAccount NewAccount(ICustomer customer)
        => new Account(customer);

    public ICredit NewCredit(IAccount account, PositiveMoney amountToDeposit, DateTime transactionDate)
        => new Credit(account, amountToDeposit, transactionDate);

    public ICustomer NewCustomer(SSN ssn, Name name)
        => new Customer(ssn, name);

    public IDebit NewDebit(IAccount account, PositiveMoney amountToWithdraw, DateTime transactionDate)
        => new Debit(account, amountToWithdraw, transactionDate);

    public IConversation NewConversation(
        string title,
        string agentId,
        string modelId,
        Guid? userId = null,
        Guid? tenantId = null,
        string? metadataJson = null,
        Guid? id = null)
        => new Conversation(title, agentId, modelId, userId, tenantId, metadataJson, id);

    public IConversationItem NewConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        TokenUsage? usage = null,
        Guid? id = null)
        => new ConversationItem(conversationId, sequence, role, contentJson, usage, id);
}
