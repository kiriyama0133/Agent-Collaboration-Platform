using MafService.Application.Exceptions;
using MafService.Application.Interfaces;
using MafService.Domain.Conversations;

namespace MafService.Application.Boundaries.Conversations;

public sealed class CreateConversationInput : IInputType
{
    public string Title { get; }
    public string AgentId { get; }
    public string? ModelId { get; }
    public Guid? UserId { get; }
    public Guid? TenantId { get; }

    public CreateConversationInput(
        string? title = null,
        string? agentId = null,
        string? modelId = null,
        Guid? userId = null,
        Guid? tenantId = null)
    {
        if (title is not null && title.Trim().Length > 200)
        {
            throw new InputValidationException($"{nameof(title)} cannot exceed 200 characters.");
        }

        Title = string.IsNullOrWhiteSpace(title) ? "New Conversation" : title.Trim();
        AgentId = string.IsNullOrWhiteSpace(agentId) ? ConversationAgents.Default : agentId.Trim();
        ModelId = string.IsNullOrWhiteSpace(modelId) ? null : modelId.Trim();
        UserId = userId;
        TenantId = tenantId;
    }
}
