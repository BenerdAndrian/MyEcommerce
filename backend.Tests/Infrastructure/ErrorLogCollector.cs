using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace backend.Tests.Infrastructure;

// AppHarness chế độ HTTP: giữ lại log mức Error (ExceptionMiddleware ghi exception của mọi 5xx) để test in ra nguyên nhân.
public sealed class ErrorLogCollector : ILoggerProvider
{
    public ConcurrentQueue<string> Errors { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Collector(this);

    public void Dispose()
    {
    }

    private sealed class Collector(ErrorLogCollector owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var first = exception == null ? "" : $" | {exception.GetType().Name}: {exception.Message} @ {exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}";
            owner.Errors.Enqueue(formatter(state, exception) + first);
        }
    }
}
