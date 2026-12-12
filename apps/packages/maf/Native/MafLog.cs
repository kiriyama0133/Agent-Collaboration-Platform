using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Maf.Native;

/// <summary>
/// 进程内的环形日志。Node 侧没法直接读 .NET 的控制台输出（会串进 stdout 管道），
/// 所以留一个可轮询的缓冲：出问题时 <c>Diagnostics.takeLogs</c> 一次拿全。
/// </summary>
internal static class MafLog
{
    private const int Capacity = 1000;

    private static readonly ConcurrentQueue<Entry> Entries = new();
    private static long _sequence;

    public static void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var seq = Interlocked.Increment(ref _sequence);
        Entries.Enqueue(new Entry(seq, DateTimeOffset.UtcNow, level.ToString(), category, message, exception?.ToString()));

        while (Entries.Count > Capacity && Entries.TryDequeue(out _))
        {
        }
    }

    public static IReadOnlyList<Entry> Since(long sequence)
        => Entries.Where(entry => entry.Seq > sequence).ToList();

    internal sealed record Entry(long Seq, DateTimeOffset At, string Level, string Category, string Message, string? Exception);

    internal sealed class Provider : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Logger(categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel)) return;

                Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
