using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Maf.Design.Application;

namespace Maf.Design.Infrastructure;

public sealed class MafDesignAgentRunner(DesignAgentBuilder agentBuilder) : IDesignAgentRunner
{
    public async IAsyncEnumerable<DesignAgentRunUpdate> RunStreamingAsync(
        DesignAgentRunRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var agent = agentBuilder(
            request.AgentName,
            request.Instructions,
            request.Tools,
            request.MaxRounds,
            request.ContextTrimmerOverride);

        await foreach (var update in agent.RunStreamingAsync(request.Messages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new DesignAgentRunUpdate(update.Text);
            }
        }
    }
}

public sealed class ChannelChatEventPublisher(ChannelWriter<ChatStreamEvent> writer) : IChatEventPublisher
{
    public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        => writer.WriteAsync(chatEvent, cancellationToken);
}

public sealed class LlmDesignPlanParser : ILlmDesignPlanParser
{
    private static readonly JsonSerializerOptions LooseJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public ParsedDesignPlanDraft? TryParsePlanDraft(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;
        var first = rawText.IndexOf('{');
        var last = rawText.LastIndexOf('}');
        if (first < 0 || last <= first) return null;

        try
        {
            var schema = JsonSerializer.Deserialize<RawDesignPlanSchema>(rawText[first..(last + 1)], LooseJsonOptions);
            if (schema is null) return null;

            var steps = (schema.Steps ?? [])
                .Select(s => new ParsedDesignPlanStepDraft(s.Id, s.Title, s.Description))
                .ToList();
            var options = (schema.Options ?? [])
                .Select(o => new ParsedDesignPlanOptionDraft(o.Id, o.Label, o.Description, o.Recommended ?? false))
                .ToList();

            return new ParsedDesignPlanDraft(schema.Title, schema.Summary, steps, schema.Question, options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record RawDesignPlanStep(string? Id, string? Title, string? Description);
    private sealed record RawDesignPlanOption(string? Id, string? Label, string? Description, bool? Recommended);
    private sealed record RawDesignPlanSchema(
        string? Title,
        string? Summary,
        List<RawDesignPlanStep>? Steps,
        string? Question,
        List<RawDesignPlanOption>? Options);
}
