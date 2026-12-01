using System.Runtime.CompilerServices;
using System.Text;
using MafService.Application.Boundaries.Conversations;
using MafService.Domain.Conversations;
using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

/// <summary>
/// 单轮流：把模型的流式响应翻译成结构化事件，同时把思考块、工具请求、用量记进 transcript。
/// 只做「读」，不发请求也不执行工具，因此可以把某一轮单独拿出来测。
/// </summary>
internal static class TurnStreamReader
{
    internal static async IAsyncEnumerable<ChatStreamEvent> ReadAsync(
        IChatClient client,
        TurnTranscript transcript,
        ChatOptions options,
        int round,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        transcript.BeginRound();

        var thought = new StringBuilder();
        var thoughtStarted = false;

        await foreach (var update in client.GetStreamingResponseAsync(transcript.Messages, options, cancellationToken))
        {
            foreach (var part in update.Contents)
            {
                // 推理模型的思考过程（DeepSeek-R1 之类的 reasoning_content）单独成条，不混进正文
                if (part is TextReasoningContent reasoningPart && !string.IsNullOrEmpty(reasoningPart.Text))
                {
                    transcript.Reasoning.Add(reasoningPart);
                    thought.Append(reasoningPart.Text);
                    yield return thoughtStarted
                        ? ChatStreamEvents.ThoughtDelta(reasoningPart.Text)
                        : ChatStreamEvents.ThoughtStart(reasoningPart.Text);
                    thoughtStarted = true;
                }
                else if (part is FunctionCallContent call)
                {
                    transcript.Calls.Add(call);
                }

                // 用量只在最后一个 chunk 里出现，也可能整条流都没有（兼容实现不认 stream_options）
                else if (part is UsageContent { Details: { } details })
                {
                    transcript.RoundUsage = new TokenUsage(
                        (int)(details.InputTokenCount ?? 0),
                        (int)(details.OutputTokenCount ?? 0),
                        (int)(details.CachedInputTokenCount ?? 0),
                        (int)(details.ReasoningTokenCount ?? 0));
                }
            }

            if (!string.IsNullOrEmpty(update.Text))
            {
                transcript.Answer.Append(update.Text);
                yield return ChatStreamEvents.MessageDelta(update.Text);
            }
        }

        if (thought.Length > 0)
        {
            transcript.Steps.Add(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
        }

        if (transcript.RoundUsage is not null)
        {
            transcript.Usage = transcript.Usage.Add(transcript.RoundUsage);
            yield return ChatStreamEvents.Usage(round, transcript.RoundUsage);
        }
    }
}
