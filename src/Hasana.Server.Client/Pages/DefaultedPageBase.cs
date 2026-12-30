using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using PageViews = Hasana.Server.Client.Components.PageViews;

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

    /// <summary>What Hasana answered the first read of a default with after an older answer was taken for it, with the page it is for; null for none.</summary>
    private (SavedViewTarget Page, PageDefault? Default)? _newerDefault;

    /// <summary>What the address named and the page asked by once it opened on its default; null for a page whose address named something else.</summary>
    private (object Named, object Asked)? _openedOnDefault;

    /// <summary>The address the page opened on or wrote itself since; null once the person moved on from it.</summary>
    private string? _openedAddress;

    /// <summary>The address at the last parameters, the open task left aside; null before the first of a page.</summary>
    private string? _place;

    /// <summary>What the last load of the page asked by; null before the first and after one that failed.</summary>
    private object? _loaded;

    /// <summary>The last load that new parameters started.</summary>
    private Task _loading = Task.CompletedTask;

    /// <summary>Completes once it is settled whether the page shows its default or what its address names.</summary>
    private TaskCompletionSource _settled = new();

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

    /// <summary>Whether the page shows a named view, or its address names one.</summary>
    protected virtual bool IsViewNamed => false;

    /// <summary>What the address names, whose saved views a read keeps only while it still names it.</summary>
    protected virtual object Named => Target;

    /// <summary>Whether the page is read beside its default, for one that shows nothing read before <see cref="WhenSettledAsync" />.</summary>
    protected virtual bool IsReadAhead => false;

    /// <summary>Whether an address that names nothing shows the default when it is followed on the open page too, as it does when it opens the page.</summary>
    protected virtual bool IsDefaultFollowed => false;

    /// <summary>Whether the parameters came with another address of the open page, besides its open task, on a page where <see cref="IsDefaultFollowed" />.</summary>
    protected bool IsPlaceNew { get; private set; }

    /// <summary>Whether the person has something open over the page that its address does not name.</summary>
    protected virtual bool IsSomethingOpen => false;

    /// <summary>What the page shows now: which page it is and what it asks the server by.</summary>
    protected (SavedViewTarget Page, object Asked) KeptAs => (Target, Asked);

    private string Address => new Uri(Navigation.Uri).AbsoluteUri;

    /// <summary>Whether the page shows a default or a view that its address does not hold yet.</summary>
    protected bool IsAddressBehind => _addressAfterRender is not null;

    [Inject]
    protected NavigationManager Navigation { get; set; } = null!;

    [Inject]
    protected ISavedViewService Views { get; set; } = null!;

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
        if (_openedAddress is not null)
            _openedAddress = Navigation.ToAbsoluteUri(address).AbsoluteUri;

        Navigation.Replace(address);
    }

    protected sealed override async Task OnParametersSetAsync()
    {
        if (HasLeft)
            return;

        if (_shownPage != Target)
            LeavePage();

        FollowAddress();
        TakeUpAddress();
        bool shouldShow = (_addressAfterRender is var (_, _, named) && !HasMovedOn(named)) || (IsPlaceNew && !IsAddressNaming);
        _addressAfterRender = null;
        await base.OnParametersSetAsync();
        if (!await TryShowSavedAsync(shouldShow))
            return;

        bool isAskedAnew = !Equals(_loaded, Asked);
        if (isAskedAnew)
            _settled = new TaskCompletionSource();

        ShowKept();
        _settled.TrySetResult();
        if (isAskedAnew)
            _loading = LoadAsync();

        Task loading = _loading;
        await loading;
        if (loading == _loading && !HasLeft)
            await OnLoadedAsync();
    }

    /// <summary>Reads the page's data, dropping an answer that comes once the address names another page.</summary>
    protected sealed override async Task ReadAsync(CancellationToken cancellationToken)
    {
        _loaded = Asked;
        if (_settled.Task.IsCompleted)
            ShowKept();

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

    /// <summary>Waits until it is settled whether the page shows its default or what its address names; throws once another read takes the place of this one.</summary>
    protected Task WhenSettledAsync(CancellationToken cancellationToken) => _settled.Task.WaitAsync(cancellationToken);

    /// <summary>Forgets what the page kept of the page it showed before the address named another.</summary>
    protected virtual void ShowAfresh()
    {
    }

    /// <summary>Shows what screens showed lately of the page's <see cref="KeptAs" />, once that is settled, until it is read anew.</summary>
    protected virtual void ShowKept()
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
        Task<PageDefault?>? first = TakeFirstRead(page);
        PageDefault? read = await (first ?? Views.TryGetDefaultAsync(page));
        if (HasMovedOn(named))
            return false;

        Default = first is not null && _newerDefault is var (newerPage, newer) && newerPage == page ? newer : read;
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
        if (Navigation.ToAbsoluteUri(address).AbsoluteUri == Address)
            return Equals(_loaded, Asked) ? Task.CompletedTask : LoadAsync();

        Navigation.Replace(address);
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

    /// <summary>
    ///     Has the page know <paramref name="newer" /> as its default, unless it left <paramref name="page" />. A page that still shows the default it
    ///     opened on, with nothing changed, opened or moved since, shows the newer one; any other stays as it is.
    /// </summary>
    private void TakeNewer(SavedViewTarget page, PageDefault? newer)
    {
        if (_defaultReadFor != page)
        {
            _newerDefault = (page, newer);
            return;
        }

        SavedViewSettings shown = SettingsOf(Default);
        bool shouldFollow = newer is not null && IsStillOn(shown) && !SettingsOf(newer).IsSameAs(shown);
        Default = newer;
        _ = InvokeAsync(() =>
        {
            StateHasChanged();
            return shouldFollow ? ResetAsync(SettingsOf(newer)) : Task.CompletedTask;
        });
    }

    /// <summary>What a page shows by <paramref name="page" />, its default: what a page holds that was never changed when it has none.</summary>
    private static SavedViewSettings SettingsOf(PageDefault? page) => new PageViews(page, null).Baseline;

    /// <summary>Whether the page opened on its default, which held <paramref name="shown" />, and was not changed since.</summary>
    private bool IsStillOn(SavedViewSettings shown) =>
        !HasLeft && !IsSomethingOpen && _openedOnDefault is var (named, asked) && !HasMovedOn(named) && !IsViewNamed && Equals(Asked, asked) && shown.IsSameAs(Current);

    /// <summary>The first read of a default when it is for <paramref name="page" /> and not taken yet; null otherwise.</summary>
    private Task<PageDefault?>? TakeFirstRead(SavedViewTarget page)
    {
        Task<PageDefault?>? read = _firstRead is var (readPage, started) && readPage == page ? started : null;
        _firstRead = null;
        return read;
    }

    /// <summary>Notes whether the address is another one than the page opened on, and than the one shown before.</summary>
    private void FollowAddress()
    {
        if (Address != _openedAddress)
        {
            _openedAddress = null;
            _openedOnDefault = null;
        }

        string place = Navigation.GetUriWithQueryParameter(ProjectLink.TASK_QUERY, (string?)null);
        IsPlaceNew = IsDefaultFollowed && _place is not null && _place != place;
        _place = place;
    }

    private void LeavePage()
    {
        _shownPage = Target;
        _loaded = null;
        _settled = new TaskCompletionSource();
        _addressAfterRender = null;
        _openedOnDefault = null;
        _openedAddress = Address;
        _place = null;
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
        Task<bool> reading = TryReadDefaultAsync();
        if (IsReadAhead && _loaded is null && !reading.IsCompleted)
            _loading = LoadAsync();

        if (!await reading)
            return false;

        bool isOnDefault = !IsAddressNaming && !IsViewNamed;
        bool isShown = await TryShowViewAsync(true);
        _openedOnDefault = isShown && isOnDefault && _openedAddress is not null ? (Named, Asked) : null;
        return isShown;
    }
}
