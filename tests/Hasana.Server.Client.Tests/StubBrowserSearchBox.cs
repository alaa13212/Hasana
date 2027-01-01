using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserSearchBox" /> that counts what the page asked of the browser.</summary>
internal sealed class StubBrowserSearchBox : IBrowserSearchBox
{
    /// <summary>How many times the cursor was put in the field.</summary>
    public int Entered { get; private set; }

    /// <summary>How many times focus was given back to where it was.</summary>
    public int Left { get; private set; }

    /// <summary>Ends once the browser has settled the box; at once unless the test says otherwise.</summary>
    public Task Settling { get; set; } = Task.CompletedTask;

    public Task<ISearchBoxHandle> AttachAsync(ElementReference box, ElementReference field) => Task.FromResult<ISearchBoxHandle>(new Handle(this));

    private sealed class Handle(StubBrowserSearchBox browser) : ISearchBoxHandle
    {
        public Task EnterAsync()
        {
            browser.Entered++;
            return Task.CompletedTask;
        }

        public Task LeaveAsync()
        {
            browser.Left++;
            return Task.CompletedTask;
        }

        public Task SettleAsync() => browser.Settling;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
