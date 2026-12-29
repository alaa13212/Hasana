using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserAppearance" /> over <c>js/appearance.js</c>.</summary>
internal sealed class BrowserAppearance(IJSRuntime js) : IBrowserAppearance
{
    private const string READ = "hasanaAppearance.read";
    private const string CHOOSE = "hasanaAppearance.choose";

    public event EventHandler? Changed;

    public async Task<Appearance> ReadAsync()
    {
        try
        {
            return Enum.TryParse(await js.InvokeAsync<string?>(READ), true, out Appearance appearance) ? appearance : Appearance.Device;
        }
        catch (JSException)
        {
            return Appearance.Device;
        }
    }

    public async Task ChooseAsync(Appearance appearance)
    {
        try
        {
            await js.InvokeVoidAsync(CHOOSE, appearance == Appearance.Device ? null : appearance.ToString().ToLowerInvariant());
        }
        catch (JSException)
        {
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
