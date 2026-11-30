using MafService.Domain.Accounts;
using MafService.Domain.Conversations;
using MafService.Domain.Customers;
using MafService.Domain.ValueObjects;

namespace MafService.Domain;

/// <summary>
/// The <c>IEntityFactory</c> interface defines a contract for creating instances of domain entities.
/// </summary>
public interface IEntityFactory
{
    ICustomer NewCustomer(SSN ssn, Name name);
    IAccount NewAccount(ICustomer customer);
    ICredit NewCredit(IAccount account, PositiveMoney amountToDeposit, DateTime transactionDate);
    IDebit NewDebit(IAccount account, PositiveMoney amountToWithdraw, DateTime transactionDate);

    IConversation NewConversation(
        string title,
        string agentId,
        string modelId,
        Guid? userId = null,
        Guid? tenantId = null,
        string? metadataJson = null,
        Guid? id = null);

    IConversationItem NewConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        TokenUsage? usage = null,
        Guid? id = null);
}
