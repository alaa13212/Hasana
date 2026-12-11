using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserElements" /> that counts the times text was selected.</summary>
internal sealed class StubBrowserElements : IBrowserElements
{
    public int Selections { get; private set; }

    public Task SelectTextAsync(string elementId)
    {
        Selections++;
        return Task.CompletedTask;
    }
}
