using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace SmartMigrator.Tests.Infrastructure;

/// <summary>Logları bellekte toplayan basit sağlayıcı; testlerde log içeriğini doğrulamak için.</summary>
public sealed class ListLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, EventId Id, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new ListLogger(this);
    public void Dispose() { }

    public IEnumerable<string> Messages => Entries.Select(e => e.Message);

    private sealed class ListLogger(ListLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.Entries.Enqueue((logLevel, eventId, formatter(state, exception)));
    }
}
