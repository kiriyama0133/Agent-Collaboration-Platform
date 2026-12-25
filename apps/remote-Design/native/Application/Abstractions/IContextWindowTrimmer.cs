using Microsoft.Extensions.AI;

namespace Maf.Design.Application;

public static class ContextMetadataKeys
{
    public const string SyntheticImageFlag = "__synthetic_tool_image";
}

public sealed record TrimmedContext(List<ChatMessage> Messages, int DroppedMessages, int EstimatedTokens);

public interface ITokenEstimator
{
    int Estimate(IEnumerable<ChatMessage> messages);
    int Estimate(ChatMessage message);
    int EstimateText(string? text);
}

public interface IContextWindowTrimmer
{
    TrimmedContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens);
}
