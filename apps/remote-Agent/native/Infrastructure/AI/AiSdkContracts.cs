using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

public interface IAiClientProvider
{
    IChatClient CreateClient(AiConfig config);
    ProviderAdapter ResolveAdapter(string? endpoint, string? modelId);
}

public interface IAgentTool
{
    AITool Definition { get; }
    bool IsAvailable => true;
}

public interface IClientTool : IAgentTool
{
    JsonElement Parameters => default;
    Task<ClientToolResult> InvokeAsync(string callId, IDictionary<string, object?>? arguments, CancellationToken cancellationToken);
}

public interface IClientToolBroker
{
    void Register(string connectionId, string? projectId, IReadOnlyList<ClientToolDeclaration> declarations);
    void Unregister(string connectionId);
    IReadOnlyList<IAgentTool> Resolve(string connectionId, string? projectId);
    Task<ClientToolResult> RequestAsync(string connectionId, string callId, string toolName, JsonElement? arguments, CancellationToken cancellationToken);
    bool TryComplete(string connectionId, string callId, string result, bool failed, IReadOnlyList<ChatAttachment>? attachments = null);
}

public delegate ChatClientAgent AgentBuilder(
    string name,
    string? instructions,
    Func<string, bool>? toolFilter,
    int maxRounds,
    IChatMessageContextTrimmer? contextTrimmerOverride = null);

public sealed record TrimmedChatContext(List<ChatMessage> Messages, int DroppedMessages, int EstimatedTokens);

/// <summary>基础设施层 AI SDK Token 估算抽象。</summary>
public interface ITokenEstimator
{
    int Estimate(IEnumerable<ChatMessage> messages);
    int Estimate(ChatMessage message);
    int EstimateText(string? text);
}

/// <summary>基础设施层 AI SDK <see cref="ChatMessage"/> 级上下文裁切器（用于多轮工具调用中间件二次裁剪）。</summary>
public interface IChatMessageContextTrimmer
{
    TrimmedChatContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens);
}
