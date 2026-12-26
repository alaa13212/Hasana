using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>Logs with the log that <paramref name="log" /> finds for the calling test.</summary>
internal sealed class WorldLog(Func<ServerLog> log) : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => log().CreateLogger(string.Empty).IsEnabled(logLevel);

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        log().CreateLogger(string.Empty).Log(logLevel, eventId, state, exception, formatter);

    public void Dispose()
    {
    }
}
