using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserAppearance" /> that keeps the appearance chosen.</summary>
internal sealed class StubBrowserAppearance : IBrowserAppearance
{
    public event EventHandler? Changed;

    public Appearance Chosen { get; private set; }

    public Task<Appearance> ReadAsync() => Task.FromResult(Chosen);

    public Task ChooseAsync(Appearance appearance)
    {
        Chosen = appearance;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
}
