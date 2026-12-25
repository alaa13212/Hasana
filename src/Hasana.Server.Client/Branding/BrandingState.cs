using Hasana.Application.Branding;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Branding;

internal sealed class BrandingState(IOrganisationBrandingService branding, IBrowserBranding browser) : IBrandingState
{
    public event EventHandler? Changed;

    private Task? _load;

    public OrganisationBranding Current { get; private set; } = OrganisationBranding.NONE;

    public Task LoadAsync()
    {
        if (_load is null || (_load.IsCompleted && Current.Name.Length == 0))
            _load = ReadAsync();

        return _load;
    }

    public async Task ReloadAsync()
    {
        await ReadAsync();
        await browser.ApplyAsync(Current);
    }

    private async Task ReadAsync()
    {
        try
        {
            Current = await branding.GetAsync(CancellationToken.None);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is HttpRequestException or RemoteServiceException or RefusedException)
        {
        }
    }
}
