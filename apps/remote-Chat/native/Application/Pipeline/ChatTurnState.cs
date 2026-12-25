using System.Collections.Concurrent;
using System.Text;
using Maf.Chat.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Application;

/// <summary>
/// Chat 单轮对话执行的线程安全状态容器（零 I/O、零事件写入）。
/// </summary>
internal sealed class ChatTurnState(
    ProviderAdapter adapter,
    int? inputTokenBudget)
{
    private readonly Lock _answerGate = new();
    private readonly Lock _stepsGate = new();
    private readonly Lock _usageGate = new();

    private readonly StringBuilder _answer = new();
    private readonly List<ChatTraceStep> _steps = [];
    private readonly ConcurrentDictionary<string, ChatMessage> _toolImagesByCallId = new(StringComparer.Ordinal);

    private int _round;
    private int _abortedWithError;
    private TokenUsage _totalUsage = TokenUsage.Zero;

    public ProviderAdapter Adapter { get; } = adapter;
    public int? InputTokenBudget { get; } = inputTokenBudget;
    public bool AbortedWithError => Volatile.Read(ref _abortedWithError) != 0;
    public bool HasToolImages => !_toolImagesByCallId.IsEmpty;

    public int NextRound() => Interlocked.Increment(ref _round) - 1;

    /// <summary>显式触发回合熔断；仅首次触发返回 true。</summary>
    public bool TryTripCircuitBreaker() => Interlocked.CompareExchange(ref _abortedWithError, 1, 0) == 0;

    public void AppendAnswer(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_answerGate) _answer.Append(text);
    }

    public string GetAnswer()
    {
        lock (_answerGate) return _answer.ToString();
    }

    public void AddStep(ChatTraceStep step)
    {
        lock (_stepsGate) _steps.Add(step);
    }

    public IReadOnlyList<ChatTraceStep> SnapshotSteps()
    {
        lock (_stepsGate) return [.. _steps];
    }

    public void AddUsage(TokenUsage usage)
    {
        lock (_usageGate) _totalUsage = _totalUsage.Add(usage);
    }

    public TokenUsage? GetTotalUsageOrNull()
    {
        lock (_usageGate) return _totalUsage.IsEmpty ? null : _totalUsage;
    }

    public void RecordToolImage(string callId, ChatMessage syntheticImageMessage)
    {
        if (!string.IsNullOrEmpty(callId))
        {
            _toolImagesByCallId[callId] = syntheticImageMessage;
        }
    }

    public bool TryGetToolImage(string callId, out ChatMessage syntheticImageMessage)
        => _toolImagesByCallId.TryGetValue(callId, out syntheticImageMessage!);
}
