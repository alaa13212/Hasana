using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>
///     A page with a saved default: shows it when the address names nothing, goes back to it on Reset, and loads whenever what it asks
///     by differs from what it last loaded.
/// </summary>
public abstract class DefaultedPageBase : ActingComponentBase
{
    /// <summary>How long the browser has to draw that a page opens before the page itself is drawn from what was read lately.</summary>
    private static readonly TimeSpan OPENING_DRAWN_IN = TimeSpan.FromMilliseconds(20);

    /// <summary>The page the address showed at the last parameters.</summary>
    private SavedViewTarget? _shownPage;

    /// <summary>The page whose default read has finished, which <see cref="Default" /> holds; null while a read for a new page is pending.</summary>
    private SavedViewTarget? _defaultReadFor;

    /// <summary>The first read of a default, with the page it is for; null once it is taken.</summary>
    private (SavedViewTarget Page, Task<PageDefault?> Read)? _firstRead;

    /// <summary>Whether the first default came from what this browser read lately, as what the page shows then does too.</summary>
    private bool _isDefaultRecent;

    /// <summary>What the page asked for alongside its default, with what it asked by then; null when it did not or once it has read.</summary>
    private (object Asked, AskedRead Read)? _askedAlongside;

    /// <summary>What the last load of the page asked by; null before the first and after one that failed.</summary>
    private object? _loaded;

    /// <summary>The last load that new parameters started.</summary>
    private Task _loading = Task.CompletedTask;

    /// <summary>Canceled once the address names another page than the one shown.</summary>
    private CancellationTokenSource _pageLeft = new();

    /// <summary>The address to write once the page has shown, with the address it replaces and what that one named.</summary>
    private (string Address, string Replaced, object Named)? _addressAfterRender;

    /// <summary>The page's default as the server holds it; null while it is not read.</summary>
    protected PageDefault? Default { get; private set; }

    /// <summary>The page the default belongs to.</summary>
    protected abstract SavedViewTarget Target { get; }

    /// <summary>What the page holds now, of what it offers.</summary>
    protected abstract SavedViewSettings Current { get; }

    /// <summary>What the page asks the server by, besides which page it is: a value equal to another when both ask for the same.</summary>
    protected abstract object Asked { get; }

    /// <summary>Whether the address already names something of what a default holds, which it then shows in place of the default.</summary>
    protected abstract bool IsAddressNaming { get; }

    /// <summary>What the address names, whose saved views a read keeps only while it still names it.</summary>
    protected virtual object Named => Target;

    protected override bool ShouldShowRecent => true;

    /// <summary>Whether the page shows a default or a view that its address does not hold yet.</summary>
    protected bool IsAddressBehind => _addressAfterRender is not null;

    [Inject]
    protected NavigationManager Navigation { get; set; } = null!;

    [Inject]
    protected ISavedViewService Views { get; set; } = null!;

    [Inject]
    private IEarlyAnswers Early { get; set; } = null!;

    [Inject]
    private TimeProvider Clock { get; set; } = null!;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _pageLeft.Dispose();
        GC.SuppressFinalize(this);
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        SavedViewTarget page = Target;
        _firstRead = (page, ReadFirstDefaultAsync(page));
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (_addressAfterRender is not var (address, replaced, _) || Navigation.Uri != replaced)
            return;

        _addressAfterRender = null;
        Navigation.NavigateTo(address, replace: true);
    }

    protected sealed override async Task OnParametersSetAsync()
    {
        if (HasLeft)
            return;

        if (_shownPage != Target)
            LeavePage();

        TakeUpAddress();
        bool shouldShow = _addressAfterRender is var (_, _, named) && !HasMovedOn(named);
        _addressAfterRender = null;
        await base.OnParametersSetAsync();
        AskAlongsideDefault();
        if (!await TryShowSavedAsync(shouldShow))
            return;

        if (!Equals(_loaded, Asked))
        {
            OfferAskedAlongside();
            _loading = LoadAsync();
        }

        Task loading = _loading;
        await loading;
        if (loading == _loading && !HasLeft)
            await OnLoadedAsync();
    }

    /// <summary>Reads the page's data, dropping an answer that comes once the address names another page.</summary>
    protected sealed override async Task ReadAsync(CancellationToken cancellationToken)
    {
        _loaded = Asked;
        _askedAlongside = null;
        CancellationToken pageLeft = _pageLeft.Token;
        using CancellationTokenSource dropped = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, pageLeft);
        try
        {
            await ReadPageAsync(dropped.Token);
        }
        catch (OperationCanceledException) when (pageLeft.IsCancellationRequested)
        {
        }
        catch (Exception failure) when (failure is not RefusedException && !dropped.IsCancellationRequested)
        {
            _loaded = null;
            throw;
        }
    }

    /// <summary>Reads what the page shows from the server.</summary>
    protected abstract Task ReadPageAsync(CancellationToken cancellationToken);

    /// <summary>Asks through <paramref name="early" /> for the read the page waits for longest, as its next load makes it; null when that is not known.</summary>
    protected virtual AskedRead? AskEarly(IEarlyAnswers early) => null;

    /// <summary>Forgets what the page kept of the page it showed before the address named another.</summary>
    protected virtual void ShowAfresh()
    {
    }

    /// <summary>Takes up what the new parameters hold, before the default or a view is shown over it.</summary>
    protected virtual void TakeUpAddress()
    {
    }

    /// <summary>Runs after new parameters once what they ask for is loaded.</summary>
    protected virtual Task OnLoadedAsync() => Task.CompletedTask;

    /// <summary>
    ///     Shows the page's saved view as the address names it, which without named views is the default of a page newly shown or of one
    ///     whose address does not hold it yet.
    /// </summary>
    /// <returns>Whether the address still names what it named before any read this took.</returns>
    protected virtual Task<bool> TryShowViewAsync(bool shouldShow)
    {
        if (shouldShow)
            ShowDefault();

        return Task.FromResult(true);
    }

    /// <summary>
    ///     Reads the default of the page the address shows and keeps it, unless the address has moved on before the read answers.
    ///     Every read of the default goes through here.
    /// </summary>
    /// <returns>Whether the read was kept.</returns>
    protected async Task<bool> TryReadDefaultAsync()
    {
        SavedViewTarget page = Target;
        object named = Named;
        PageDefault? read = await (TakeFirstRead(page) ?? Views.TryGetDefaultAsync(page));
        if (HasMovedOn(named))
            return false;

        Default = read;
        _defaultReadFor = page;
        return true;
    }

    /// <summary>Whether the address names something else than <paramref name="named" /> now.</summary>
    protected bool HasMovedOn(object named) => !Equals(Named, named);

    /// <summary>Shows the page as <paramref name="settings" /> hold it, and its address with it.</summary>
    protected Task ResetAsync(SavedViewSettings settings)
    {
        _addressAfterRender = null;
        Show(settings);
        return MoveToAsync(AddressOf(settings));
    }

    /// <summary>Replaces the page's address with <paramref name="address" />, whose parameters load the page; loads it here when the address is that already.</summary>
    protected Task MoveToAsync(string address)
    {
        if (Navigation.ToAbsoluteUri(address).AbsoluteUri == new Uri(Navigation.Uri).AbsoluteUri)
            return Equals(_loaded, Asked) ? Task.CompletedTask : LoadAsync();

        Navigation.NavigateTo(address, replace: true);
        return Task.CompletedTask;
    }

    /// <summary>Takes up what the page keeps of <paramref name="settings" /> outside its address.</summary>
    protected virtual void Show(SavedViewSettings settings)
    {
    }

    /// <summary>The address of this page showing <paramref name="settings" />.</summary>
    protected abstract string AddressOf(SavedViewSettings settings);

    /// <summary>Shows the page as <paramref name="settings" /> hold it, and its address with it once the page has shown.</summary>
    protected void ShowAndNavigate(SavedViewSettings settings)
    {
        Show(settings);
        NavigateAfterRender(AddressOf(settings));
    }

    /// <summary>Replaces the page's address with <paramref name="address" /> once the page has shown, unless it is another one by then.</summary>
    protected void NavigateAfterRender(string address) => _addressAfterRender = (address, Navigation.Uri, Named);

    /// <summary>Shows the page by its default, unless it has none or the address names something else.</summary>
    private void ShowDefault()
    {
        if (Default?.View is { } view && !IsAddressNaming)
            ShowAndNavigate(view.Settings);
    }

    /// <summary>The default of <paramref name="page" /> as this browser read it lately, or else as Hasana answers it.</summary>
    private async Task<PageDefault?> ReadFirstDefaultAsync(SavedViewTarget page)
    {
        RecentReading recent = new(Clock.GetTimestamp()) { CanShowOlder = true };
        PageDefault? read = await recent.RunAsync(() => Views.TryGetDefaultAsync(page), newer => TakeNewer(page, newer));
        _isDefaultRecent = recent.IsRenewing;
        if (_isDefaultRecent)
            await Task.Delay(OPENING_DRAWN_IN, Clock);

        return read;
    }

    /// <summary>Has the page know <paramref name="newer" /> as its default, unless it left <paramref name="page" />; what it shows stays.</summary>
    private void TakeNewer(SavedViewTarget page, PageDefault? newer)
    {
        if (_defaultReadFor != page)
            return;

        Default = newer;
        _ = InvokeAsync(StateHasChanged);
    }

    /// <summary>The first read of a default when it is for <paramref name="page" /> and not taken yet; null otherwise.</summary>
    private Task<PageDefault?>? TakeFirstRead(SavedViewTarget page)
    {
        Task<PageDefault?>? read = _firstRead is var (readPage, started) && readPage == page ? started : null;
        _firstRead = null;
        return read;
    }

    /// <summary>Asks for what the page shows without a default while its first default is still being read, unless the address names something.</summary>
    private void AskAlongsideDefault()
    {
        if (_firstRead is not var (page, read) || page != Target || read.IsCompleted || _isDefaultRecent || IsAddressNaming || _askedAlongside is not null)
            return;

        if (AskEarly(Early) is { } asked)
            _askedAlongside = (Asked, asked);
    }

    /// <summary>Lets the load about to start take what was asked alongside the default, when it asks by the same.</summary>
    private void OfferAskedAlongside()
    {
        if (_askedAlongside is var (askedBy, read) && Equals(askedBy, Asked))
            Early.Offer(read);
    }

    private void LeavePage()
    {
        _askedAlongside = null;
        _shownPage = Target;
        _loaded = null;
        _addressAfterRender = null;
        _pageLeft.Cancel();
        _pageLeft.Dispose();
        _pageLeft = new CancellationTokenSource();
        ShowAfresh();
    }

    /// <summary>
    ///     Reads the default the first time the address names the page, and shows the page by its default or its view unless the address
    ///     names something else. A read that answers after the address has moved on is dropped.
    /// </summary>
    /// <returns>Whether the address still names what it named.</returns>
    private async Task<bool> TryShowSavedAsync(bool shouldShow)
    {
        bool isNewPage = _defaultReadFor != Target;
        if (!isNewPage)
            return await TryShowViewAsync(shouldShow);

        _defaultReadFor = null;
        return await TryReadDefaultAsync() && await TryShowViewAsync(true);
    }
}
