using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application;

/// <summary>
/// 将前端跨进程工具 (<see cref="IClientTool"/>) 与原生服务端工具适配为支持并发调用的 <see cref="AIFunction"/>。
/// </summary>
internal static class AgentToolAdapters
{
    public const int MaxIdleRounds = 3;
    public const int MaxToolResultChars = 32_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public static List<AITool> WrapAll(
        IReadOnlyList<IAgentTool> tools,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger)
    {
        var wrapped = new List<AITool>(tools.Count);
        foreach (var tool in tools)
        {
            if (tool is IClientTool clientTool)
            {
                wrapped.Add(new InvocableClientAIFunction(clientTool, state, writer, logger));
            }
            else if (tool.Definition is AIFunction serverFn)
            {
                wrapped.Add(new TracingServerAIFunction(serverFn, state, writer, logger));
            }
        }
        return wrapped;
    }

    public static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    private static async Task CheckToolHealthAsync(
        bool failed,
        FunctionInvocationContext? ctx,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        CancellationToken cancellationToken)
    {
        if (state.RecordToolOutcomeAndCheckStuck(failed, MaxIdleRounds))
        {
            if (ctx is not null) ctx.Terminate = true;
            await writer.WriteAsync(
                ChatStreamEvents.Error("tool_stuck", $"连续 {MaxIdleRounds} 次工具调用失败，本轮已中止"),
                cancellationToken);
        }
    }

    private sealed class InvocableClientAIFunction(
        IClientTool clientTool,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger) : AIFunction
    {
        public override string Name => clientTool.Definition.Name;
        public override string Description => clientTool.Definition.Description;
        public override JsonElement JsonSchema => clientTool.Parameters;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var ctx = FunctionInvokingChatClient.CurrentContext;
            var callId = ctx?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var dict = arguments.Count > 0
                    ? arguments.ToDictionary(kv => kv.Key, kv => kv.Value)
                    : null;
                var outcome = await clientTool.InvokeAsync(callId, dict, cancellationToken);
                var resultText = Clip(outcome.Result);

                if (outcome.Attachments is { Count: > 0 })
                {
                    state.ToolImagesByCallId[callId] = AgentMessageFactory.BuildSyntheticToolImageMessage(Name, outcome.Attachments);
                }

                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, outcome.Failed), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, outcome.Failed));

                await CheckToolHealthAsync(outcome.Failed, ctx, state, writer, cancellationToken);
                return resultText;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Client tool {ToolName} failed", Name);
                var resultText = Clip(ex.Message);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, true));
                await CheckToolHealthAsync(true, ctx, state, writer, cancellationToken);
                return resultText;
            }
        }
    }

    private sealed class TracingServerAIFunction(
        AIFunction inner,
        AgentTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var ctx = FunctionInvokingChatClient.CurrentContext;
            var callId = ctx?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var raw = await base.InvokeCoreAsync(arguments, cancellationToken);
                var text = raw switch
                {
                    null => string.Empty,
                    string str => str,
                    JsonElement { ValueKind: JsonValueKind.String } jsonStr => jsonStr.GetString() ?? string.Empty,
                    _ => JsonSerializer.Serialize(raw, WireOptions)
                };
                var clipped = Clip(text);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, false), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, false));
                await CheckToolHealthAsync(false, ctx, state, writer, cancellationToken);
                return clipped;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Server tool {ToolName} failed", Name);
                var clipped = Clip(ex.Message);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, true));
                await CheckToolHealthAsync(true, ctx, state, writer, cancellationToken);
                return clipped;
            }
        }
    }
}
