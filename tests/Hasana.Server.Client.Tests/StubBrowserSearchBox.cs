using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserSearchBox" /> that counts what the page asked of the browser.</summary>
internal sealed class StubBrowserSearchBox : IBrowserSearchBox
{
    /// <summary>How many times the cursor was put in the field.</summary>
    public int Entered { get; private set; }

    /// <summary>Whether the cursor was last to come back to the field when the list closes.</summary>
    public bool IsBackInField { get; private set; }

    /// <summary>Whether the browser cannot put the cursor in the field.</summary>
    public bool IsBroken { get; set; }

    /// <summary>How many times focus was given back to where it was.</summary>
    public int Left { get; private set; }

    /// <summary>Runs when focus is given back.</summary>
    public Action? Leaving { get; set; }

    /// <summary>How many times the box was asked to settle.</summary>
    public int Settled { get; private set; }

    /// <summary>Ends once the browser has settled the box; at once unless the test says otherwise.</summary>
    public Task Settling { get; set; } = Task.CompletedTask;

    public Task<ISearchBoxHandle> AttachAsync(ElementReference box, ElementReference field) => Task.FromResult<ISearchBoxHandle>(new Handle(this));

    private sealed class Handle(StubBrowserSearchBox browser) : ISearchBoxHandle
    {
        public Task<bool> EnterAsync(bool isBackInField)
        {
            browser.Entered++;
            browser.IsBackInField = isBackInField;
            return Task.FromResult(!browser.IsBroken);
        }

        public Task LeaveAsync()
        {
            browser.Left++;
            browser.Leaving?.Invoke();
            return Task.CompletedTask;
        }

        public Task SettleAsync()
        {
            browser.Settled++;
            return browser.Settling;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
