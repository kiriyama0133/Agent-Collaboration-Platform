using System.Collections.Concurrent;
using System.Text;
using Maf.Agent.Domain;

namespace Maf.Agent.Application;

public readonly record struct ToolBatchEvaluation(
    bool BatchCompleted,
    bool BatchAllFailed,
    int ConsecutiveFailedRounds,
    bool ShouldTripCircuitBreaker);

public sealed record PendingToolImages(string ToolName, IReadOnlyList<ChatAttachment> Attachments);

/// <summary>
/// 单轮会话执行的线程安全状态容器（零 I/O、零 AI SDK 依赖、支持并发工具调用与显式熔断）。
/// </summary>
public sealed class AgentTurnState(
    ProviderAdapter adapter,
    int? inputTokenBudget,
    int maxRounds)
{
    private readonly Lock _answerGate = new();
    private readonly Lock _stepsGate = new();
    private readonly Lock _usageGate = new();
    private readonly Lock _failureGate = new();

    private readonly StringBuilder _answer = new();
    private readonly List<ChatTraceStep> _steps = [];
    private readonly ConcurrentDictionary<string, PendingToolImages> _toolImagesByCallId = new(StringComparer.Ordinal);
    private readonly Dictionary<int, BatchProgress> _batches = [];

    private int _round;
    private int _consecutiveFailedRounds;
    private int _abortedWithError;
    private TokenUsage _totalUsage = TokenUsage.Zero;

    public ProviderAdapter Adapter { get; } = adapter;
    public int? InputTokenBudget { get; } = inputTokenBudget;
    public int MaxRounds { get; } = maxRounds;

    public int CurrentRound => Volatile.Read(ref _round);
    public bool AbortedWithError => Volatile.Read(ref _abortedWithError) != 0;
    public bool HasToolImages => !_toolImagesByCallId.IsEmpty;

    public int NextRound() => Interlocked.Increment(ref _round) - 1;

    /// <summary>显式触发回合熔断；仅首次触发返回 true，保证调用方只发一次终止错误事件。</summary>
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

    public void RecordToolImages(string callId, string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        if (!string.IsNullOrEmpty(callId) && attachments.Count > 0)
        {
            _toolImagesByCallId[callId] = new PendingToolImages(toolName, attachments);
        }
    }

    public bool TryGetToolImages(string callId, out PendingToolImages images)
        => _toolImagesByCallId.TryGetValue(callId, out images!);

    /// <summary>
    /// 按模型轮次（iteration）聚合并发工具批次结果，仅更新计数与返回评估，不直接触发熔断。
    /// 仅当整批工具全部完成且零成功时，才计为 1 次连续失败轮次。
    /// </summary>
    public ToolBatchEvaluation RecordToolOutcome(int iteration, int batchSize, bool failed, int maxConsecutiveFailedRounds)
    {
        var expected = Math.Max(1, batchSize);
        lock (_failureGate)
        {
            if (!_batches.TryGetValue(iteration, out var progress))
            {
                progress = new BatchProgress();
                _batches[iteration] = progress;
            }

            if (failed) progress.Failed++;
            else progress.Succeeded++;

            if (progress.Completed < expected)
            {
                return new ToolBatchEvaluation(false, false, _consecutiveFailedRounds, false);
            }

            _batches.Remove(iteration);
            if (progress.Succeeded > 0)
            {
                _consecutiveFailedRounds = 0;
                return new ToolBatchEvaluation(true, false, 0, false);
            }

            _consecutiveFailedRounds++;
            return new ToolBatchEvaluation(
                BatchCompleted: true,
                BatchAllFailed: true,
                ConsecutiveFailedRounds: _consecutiveFailedRounds,
                ShouldTripCircuitBreaker: _consecutiveFailedRounds >= maxConsecutiveFailedRounds);
        }
    }

    /// <summary>阶段切换时重置轮次、批次计数与规划期暂存截图。</summary>
    public void ResetForNextPhase()
    {
        Interlocked.Exchange(ref _round, 0);
        lock (_failureGate)
        {
            _consecutiveFailedRounds = 0;
            _batches.Clear();
        }
        _toolImagesByCallId.Clear();
    }

    private sealed class BatchProgress
    {
        public int Succeeded;
        public int Failed;
        public int Completed => Succeeded + Failed;
    }
}
