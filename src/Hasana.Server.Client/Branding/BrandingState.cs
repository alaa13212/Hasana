using Hasana.Application.Branding;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Branding;

internal sealed class BrandingState(IOrganisationBrandingService branding, IBrowserBranding browser) : IBrandingState
{
    public event EventHandler? Changed;

    private readonly LateReading _reading = new();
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
            await _reading.ReadAsync(() => branding.GetAsync(CancellationToken.None), ShowAsync);
        }
        catch (Exception exception) when (exception is HttpRequestException or RemoteServiceException or RefusedException)
        {
        }
    }

    /// <summary>Shows <paramref name="read" />; when it replaces a copy, gives the page its colours and icons too.</summary>
    private async Task ShowAsync(OrganisationBranding read, bool isLate)
    {
        bool isReplaced = isLate && read != Current;
        Current = read;
        Changed?.Invoke(this, EventArgs.Empty);
        if (isReplaced)
            await browser.ApplyAsync(read);
    }
}
