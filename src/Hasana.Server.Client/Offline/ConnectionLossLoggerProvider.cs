using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Offline;

/// <summary>Logs through <paramref name="inner" />, with a part of a page that failed for want of a connection as a warning: Blazor shows its error bar for a critical entry.</summary>
internal sealed class ConnectionLossLoggerProvider(ILoggerProvider inner) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new ConnectionLossLogger(inner.CreateLogger(categoryName));

    public void Dispose() => inner.Dispose();

    private sealed class ConnectionLossLogger(ILogger inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            inner.Log(exception?.GetBaseException() is RefusedException { Reason: Refusal.NoConnection } ? LogLevel.Warning : logLevel, eventId, state, exception, formatter);
    }
}
