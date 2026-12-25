using Hasana.Application.Refusals;
using Hasana.Server.Client.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Client.Tests;

/// <summary>Which failures of a page open Blazor's error bar.</summary>
public sealed class ConnectionLossLoggerTests
{
    [Fact]
    public void A_page_that_fails_for_want_of_a_connection_is_a_warning_and_any_other_failure_stays_critical()
    {
        BrowserLog browser = new();
        using ServiceProvider services = new ServiceCollection().AddLogging(logging => logging.AddProvider(browser)).SoftenConnectionLosses().BuildServiceProvider();
        ILogger page = services.GetRequiredService<ILoggerFactory>().CreateLogger("Page");

        page.LogCritical(new RefusedException(Refusal.NoConnection), "Unhandled");
        page.LogCritical(new RefusedException(Refusal.UnknownTask), "Unhandled");
        page.LogCritical(new InvalidOperationException("Failed"), "Unhandled");

        Assert.Equal([LogLevel.Warning, LogLevel.Critical, LogLevel.Critical], browser.Levels);
    }

    /// <summary>A log that notes how serious each entry is.</summary>
    private sealed class BrowserLog : ILoggerProvider, ILogger
    {
        public List<LogLevel> Levels { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);

        public void Dispose()
        {
        }
    }
}
