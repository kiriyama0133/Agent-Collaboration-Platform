using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Repositories;
using MafService.Application.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace MafService.Application.Agent;

public sealed class ChatTurnRunner(
    IDynamicChatClient chatClient,
    IConversationTurnWriter turnWriter,
    IEnumerable<IChatTool> tools,
    ILogger<ChatTurnRunner> logger) : IChatTurnRunner
{
    // 工具回合上限：模型连续要工具时防止无限循环
    private const int MaxRounds = 4;

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private readonly IDynamicChatClient _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
    private readonly IConversationTurnWriter _turnWriter = turnWriter ?? throw new ArgumentNullException(nameof(turnWriter));
    private readonly IReadOnlyList<IChatTool> _tools = tools?.ToList() ?? throw new ArgumentNullException(nameof(tools));
    private readonly ILogger<ChatTurnRunner> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        Guid conversationId,
        string modelId,
        string endpoint,
        IReadOnlyList<ChatTurnMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var chatMessages = messages
            .Select(message => new ChatMessage(
                string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                    ? ChatRole.Assistant
                    : ChatRole.User,
                message.Text))
            .ToList();

        var definitions = _tools.Select(tool => (AITool)tool.Definition).ToList();
        var options = new ChatOptions
        {
            ConversationId = conversationId.ToString(),
            Tools = definitions.Count > 0 ? definitions : null
        };

        var steps = new List<ChatTraceStep>();
        var answer = new StringBuilder();
        var stopwatch = Stopwatch.StartNew();

        yield return ChatStreamEvents.TurnStarted(modelId);

        for (var round = 0; round < MaxRounds; round++)
        {
            var calls = new List<FunctionCallContent>();
            var thought = new StringBuilder();
            var thoughtStarted = false;

            await foreach (var update in _chatClient.GetStreamingResponseAsync(chatMessages, options, cancellationToken))
            {
                foreach (var part in update.Contents)
                {
                    // 推理模型的思考过程（DeepSeek-R1 之类的 reasoning_content）单独成条，不混进正文
                    if (part is TextReasoningContent reasoning && !string.IsNullOrEmpty(reasoning.Text))
                    {
                        thought.Append(reasoning.Text);
                        yield return thoughtStarted
                            ? ChatStreamEvents.ThoughtDelta(reasoning.Text)
                            : ChatStreamEvents.ThoughtStart(reasoning.Text);
                        thoughtStarted = true;
                    }
                    else if (part is FunctionCallContent call)
                    {
                        calls.Add(call);
                    }
                }

                if (!string.IsNullOrEmpty(update.Text))
                {
                    answer.Append(update.Text);
                    yield return ChatStreamEvents.MessageDelta(update.Text);
                }
            }

            if (thought.Length > 0)
            {
                steps.Add(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
            }

            if (calls.Count == 0)
            {
                break;
            }

            // 模型的工具请求必须回填进上下文，否则下一轮它不知道自己在等哪些结果
            chatMessages.Add(new ChatMessage(ChatRole.Assistant, calls.Cast<AIContent>().ToList()));

            foreach (var call in calls)
            {
                var args = ToJson(call.Arguments);
                yield return ChatStreamEvents.ToolCall(call.CallId, call.Name, args);

                var elapsed = Stopwatch.StartNew();
                var failed = false;
                string result;

                try
                {
                    result = await InvokeAsync(call, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failed = true;
                    result = exception.Message;
                    _logger.LogWarning(exception, "Tool {ToolName} failed", call.Name);
                }

                elapsed.Stop();

                yield return ChatStreamEvents.ToolResult(call.CallId, call.Name, result, elapsed.ElapsedMilliseconds, failed);
                steps.Add(new ChatTraceStep("tool", null, call.Name, args, result, elapsed.ElapsedMilliseconds, failed));

                chatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
            }
        }

        stopwatch.Stop();
        yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);

        await _turnWriter.PersistTurnAsync(
            new ChatTurnRecord(
                conversationId,
                modelId,
                endpoint,
                "chat",
                messages.LastOrDefault(message => string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))?.Text ?? string.Empty,
                answer.ToString(),
                steps),
            cancellationToken);
    }

    private async Task<string> InvokeAsync(FunctionCallContent call, CancellationToken cancellationToken)
    {
        var tool = _tools.FirstOrDefault(candidate =>
            string.Equals(candidate.Definition.Name, call.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"模型请求了未注册的工具 {call.Name}");

        var arguments = new AIFunctionArguments(call.Arguments ?? new Dictionary<string, object?>());
        var result = await tool.Definition.InvokeAsync(arguments, cancellationToken);

        return result switch
        {
            null => string.Empty,
            string text => text,
            _ => JsonSerializer.Serialize(result, WireOptions)
        };
    }

    private static JsonElement? ToJson(IDictionary<string, object?>? arguments)
        => arguments is null || arguments.Count == 0
            ? null
            : JsonSerializer.SerializeToElement(arguments, WireOptions);
}
