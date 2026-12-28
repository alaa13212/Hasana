using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a server logs at <paramref name="lowest" /> or above, each message followed by its exception, if any.</summary>
internal sealed class ServerLog(LogLevel lowest) : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public ILogger CreateLogger(string categoryName) => new Sink(lowest, _messages);

    /// <summary>Whether a message holds <paramref name="text" />.</summary>
    public bool Has(string text) => _messages.Any(message => message.Contains(text, StringComparison.Ordinal));

    /// <summary>The one message that holds <paramref name="text" />.</summary>
    public string Single(string text) => Assert.Single(_messages, message => message.Contains(text, StringComparison.Ordinal));

    public async Task WaitForAsync(string text, CancellationToken cancellationToken)
    {
        using CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        patience.CancelAfter(TimeSpan.FromMinutes(2));
        while (!Has(text))
            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, patience.Token);
    }

    public void Dispose()
    {
    }

    private sealed class Sink(LogLevel lowest, ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= lowest;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                messages.Enqueue(exception is null ? formatter(state, exception) : $"{formatter(state, exception)}{Environment.NewLine}{exception}");
        }
    }
}
