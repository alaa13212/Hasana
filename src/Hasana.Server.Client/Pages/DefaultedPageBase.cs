using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page with a saved default and named views: shows them when the address names nothing, and goes back to them on Reset.</summary>
public abstract class DefaultedPageBase : FilteredPageBase
{
    /// <summary>The page the address shows now.</summary>
    private object? _shownKey;

    /// <summary>The page whose default read has finished, which <see cref="Default" /> holds; null while a read for a new page is pending.</summary>
    private object? _defaultReadKey;
    private long? _appliedViewId;

    /// <summary>The sort order as the address writes it; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = SortAddress.QUERY)]
    public string? SortText { get; set; }

    /// <summary>The id of the named view the address names; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = NamedViewAddress.QUERY)]
    public long? NamedView { get; set; }

    /// <summary>The page's default as the server holds it; null while it is not read.</summary>
    protected PageDefault? Default { get; private set; }

    /// <summary>The named view the page shows, as the server holds it; null while the page shows none.</summary>
    protected SavedViewSummary? ActiveView { get; private set; }

    /// <summary>Whether the address named a named view that is gone, so the page opened on its default.</summary>
    protected bool IsViewGone { get; private set; }

    /// <summary>The page the default belongs to.</summary>
    protected abstract SavedViewTarget Target { get; }

    /// <summary>Whether the address names the view the page shows, as it does for a shared one; a personal one has no link.</summary>
    private bool IsViewLinked => !Target.IsPersonal;

    /// <summary>What the page holds now, of what it offers.</summary>
    protected abstract SavedViewSettings Current { get; }

    /// <summary>What the page opens on while it has no default.</summary>
    protected virtual SavedViewSettings Fallback => new();

    protected TaskSort Sort { get; private set; }

    protected bool IsSortDescending { get; private set; }

    /// <summary>Whether the address already names a filter, a view or a sort, which it then shows in place of the default.</summary>
    protected virtual bool IsAddressNaming => Where is not null || SortText is not null;

    [Inject]
    protected ISavedViewService Views { get; set; } = null!;

    protected override Task OnParametersSetAsync()
    {
        if (SortAddress.Read(SortText) is var (sort, isDescending))
            ApplySort(sort, isDescending);

        return base.OnParametersSetAsync();
    }

    /// <summary>
    ///     Reads the page's default and the named view it shows again, once either has been saved. Keeps the view the page moved to
    ///     while the read was pending, and drops a read that answers after the address has moved on.
    /// </summary>
    protected async Task ReadDefaultAsync()
    {
        object? key = _shownKey;
        if (!await TryReadDefaultAsync(NamedView) || ActiveView is not { } active)
            return;

        SavedViewSummary? read = await Views.TryGetViewAsync(Target, active.Id);
        if (Equals(_shownKey, key) && ReferenceEquals(ActiveView, active))
            ActiveView = read;
    }

    /// <summary>
    ///     Reads the default the first time the page shows <paramref name="key" /> and the named view whenever the address names another,
    ///     and shows the page by it unless the address names something else. A named view that is gone opens the default. A read that
    ///     answers after the address has moved on is dropped.
    /// </summary>
    protected async Task ApplyDefaultOnceAsync(object key)
    {
        _shownKey = key;
        long? namedView = NamedView;
        bool isNewPage = !Equals(_defaultReadKey, key);
        if (isNewPage)
        {
            _defaultReadKey = null;
            _appliedViewId = null;
            ActiveView = null;
            IsViewGone = false;
            if (!await TryReadDefaultAsync(namedView))
                return;
        }

        if (!IsViewLinked)
        {
            if (isNewPage)
                ShowDefault();

            return;
        }

        if (namedView is not { } viewId)
        {
            _appliedViewId = null;
            ActiveView = null;
            if (isNewPage)
                ShowDefault();

            return;
        }

        if (viewId == _appliedViewId)
            return;

        _appliedViewId = viewId;
        SavedViewSummary? named = await Views.TryGetViewAsync(Target, viewId);
        if (HasMovedOn(key, viewId))
            return;

        ActiveView = named;
        IsViewGone = ActiveView is null;
        if (ActiveView is { } view)
        {
            if (!IsAddressNaming)
                ShowAndNavigate(view.Settings);

            return;
        }

        if (!IsAddressNaming && Default?.View is { } fallback)
            ShowAndNavigate(fallback.Settings);
        else
            NavigateAfterRender(AddressOf(Current));
    }

    /// <summary>Shows the view with <paramref name="viewId" /> without naming it in the address, or the default with a notice once it is gone.</summary>
    protected async Task PickViewAsync(long viewId)
    {
        SavedViewSummary? view = await Views.TryGetViewAsync(Target, viewId);
        if (view is null)
        {
            await LeaveViewAsync();
            IsViewGone = true;
            return;
        }

        ActiveView = view;
        IsViewGone = false;
        await ResetAsync(view.Settings);
    }

    /// <summary>Leaves the named view the page shows, for the default.</summary>
    protected async Task LeaveViewAsync()
    {
        ActiveView = null;
        _appliedViewId = null;
        IsViewGone = false;
        if (await TryReadDefaultAsync(NamedView))
            await ResetAsync(Default?.View?.Settings ?? Fallback);
    }

    /// <summary>Puts the page back as the named view it shows holds it.</summary>
    protected Task ResetToActiveViewAsync() => ResetAsync(ActiveView!.Settings);

    /// <summary>Shows the page as <paramref name="settings" /> hold it, and its address with it.</summary>
    protected virtual Task ResetAsync(SavedViewSettings settings)
    {
        Show(settings);
        Navigation.NavigateTo(AddressOf(settings), replace: true);
        return LoadAsync();
    }

    /// <summary>Takes up what the page offers of <paramref name="settings" />, the filter and the sort order being the page's own to keep.</summary>
    protected virtual void Show(SavedViewSettings settings)
    {
        ApplySort(settings.Sort, settings.IsSortDescending);
        ApplyFilter(settings.Where);
    }

    /// <summary>The address of this page showing <paramref name="settings" /> and the named view it shows, keeping what else the address holds.</summary>
    protected virtual string AddressOf(SavedViewSettings settings)
    {
        Dictionary<string, object?> query = QueryOf(settings);
        if (IsViewLinked)
            query[NamedViewAddress.QUERY] = ActiveView?.Id;

        return Navigation.GetUriWithQueryParameters(query);
    }

    /// <summary>The address of this page showing the named view with <paramref name="viewId" /> alone, keeping what else the address holds.</summary>
    protected string AddressOfView(long viewId)
    {
        Dictionary<string, object?> query = QueryOf(new SavedViewSettings());
        query[NamedViewAddress.QUERY] = viewId;
        return Navigation.GetUriWithQueryParameters(query);
    }

    /// <summary>The query parameters that put <paramref name="settings" /> in the address, a null one taking its parameter out.</summary>
    protected virtual Dictionary<string, object?> QueryOf(SavedViewSettings settings) => new()
    {
        [FilterAddress.QUERY] = FilterAddress.Write(settings.Where),
        [SortAddress.QUERY] = settings.Sort == TaskSort.Position && !settings.IsSortDescending ? null : SortAddress.Write(settings.Sort, settings.IsSortDescending),
    };

    /// <summary>Orders the page by <paramref name="sort" />, naming it in the address so that the page keeps it over its default.</summary>
    protected Task SortAsync(TaskSort sort) => ChangeSortAsync(sort, sort != TaskSort.Position && IsSortDescending);

    protected Task SortDescendingAsync(bool isDescending) => ChangeSortAsync(Sort, isDescending);

    /// <summary><paramref name="address" /> keeping the filter, sort and named view the page shows.</summary>
    protected string WithPageState(string address) => address.WithFilter(Where).WithSort(SortText).WithNamedView(NamedView);

    /// <summary>Orders the page by <paramref name="sort" /> without naming it in the address.</summary>
    protected void ApplySort(TaskSort sort, bool isDescending)
    {
        Sort = sort;
        IsSortDescending = isDescending;
    }

    /// <summary>
    ///     Reads the default of the page the address shows and keeps it, unless the address has moved on from that page or from
    ///     <paramref name="namedView" /> before the read answers. Every read of the default goes through here.
    /// </summary>
    /// <returns>Whether the read was kept.</returns>
    private async Task<bool> TryReadDefaultAsync(long? namedView)
    {
        object? key = _shownKey;
        PageDefault? read = await Views.TryGetDefaultAsync(Target);
        if (HasMovedOn(key, namedView))
            return false;

        Default = read;
        _defaultReadKey = key;
        return true;
    }

    /// <summary>Whether the address has named another page or named view since the page began showing <paramref name="key" /> and <paramref name="namedView" />.</summary>
    private bool HasMovedOn(object? key, long? namedView) => !Equals(_shownKey, key) || NamedView != namedView;

    private void ShowDefault()
    {
        if (Default?.View is not { } view || IsAddressNaming)
            return;

        ShowAndNavigate(view.Settings);
    }

    private void ShowAndNavigate(SavedViewSettings settings)
    {
        Show(settings);
        NavigateAfterRender(AddressOf(settings));
    }

    private Task ChangeSortAsync(TaskSort sort, bool isDescending)
    {
        ApplySort(sort, isDescending);
        string text = SortAddress.Write(sort, isDescending);
        SortText = text;
        Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(SortAddress.QUERY, text), replace: true);
        return LoadAsync();
    }
}
