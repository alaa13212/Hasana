using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using PageViews = Hasana.Server.Client.Components.PageViews;

namespace Hasana.Server.Client.Pages;

/// <summary>A page of tasks whose address holds a filter, a sort order and, where its views are shared, the named view it shows.</summary>
public abstract class NamedViewPageBase : DefaultedPageBase
{
    private string? _parsedText;
    private long? _appliedViewId;

    /// <summary>The reading and showing of the named view with the id <see cref="_appliedViewId" />.</summary>
    private Task<bool> _showingView = Task.FromResult(true);

    /// <summary>The filter builder's conditions as the address writes them; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = FilterAddress.QUERY)]
    public string? Where { get; set; }

    /// <summary>The sort order as the address writes it; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = SortAddress.QUERY)]
    public string? SortText { get; set; }

    /// <summary>The id of the named view the address names; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = NamedViewAddress.QUERY)]
    public long? NamedView { get; set; }

    /// <summary>The filter the page shows; null for none.</summary>
    protected FilterGroup? Filter { get; private set; }

    /// <summary>Whether the page shows a filter that can be run.</summary>
    protected bool IsFiltered => Filter is not null;

    /// <summary>What the page's tasks are ordered by.</summary>
    protected TaskOrdering Ordering { get; private set; }

    protected TaskSort Sort => Ordering.By;

    protected bool IsSortDescending => Ordering.IsDescending;

    /// <summary>The named view the page shows, as the server holds it; null while the page shows none.</summary>
    protected SavedViewSummary? ActiveView { get; private set; }

    /// <summary>Whether the address named a named view that is gone.</summary>
    protected bool IsViewGone { get; private set; }

    /// <summary>What the page is compared with: the named view it shows, else its default, else a page nobody changed.</summary>
    protected SavedViewSettings Baseline => new PageViews(Default, ActiveView).Baseline;

    protected override bool IsAddressNaming => Where is not null || SortText is not null;

    protected sealed override bool IsViewNamed => NamedView is not null || ActiveView is not null;

    protected sealed override object Named => (Target, NamedView);

    protected override object Asked => (FilterAddress.Write(Filter), Ordering, AskedBesides);

    /// <summary>What the page asks the server by besides its filter and sort order; null for nothing.</summary>
    protected virtual object? AskedBesides => null;

    /// <summary>Whether the page orders its tasks by Custom fields too; an address that names one is read as naming no order where it does not.</summary>
    protected virtual bool CanSortByField => false;

    /// <summary>Whether the address names the view the page shows, as it does for a shared one; a personal one has no link.</summary>
    private bool IsViewLinked => !Target.IsPersonal;

    protected override void ShowAfresh()
    {
        _appliedViewId = null;
        ActiveView = null;
        IsViewGone = false;
        Ordering = TaskOrdering.NONE;
    }

    protected override void TakeUpAddress()
    {
        if (SortAddress.Read(SortText) is { } ordering && (CanSortByField || ordering.FieldId is null))
            Ordering = ordering;
        else if (IsAddressBehind || IsPlaceNew || (_appliedViewId is not null && NamedView != _appliedViewId))
            ApplyOwnSort();

        if (_parsedText == Where)
            return;

        _parsedText = Where;
        Filter = FilterAddress.Read(Where);
    }

    /// <summary>Shows the named view whenever the address names another, or the default of a page newly shown. A named view that is gone opens the default.</summary>
    protected sealed override async Task<bool> TryShowViewAsync(bool shouldShow)
    {
        if (!IsViewLinked)
            return await base.TryShowViewAsync(shouldShow);

        if (NamedView is not { } viewId)
        {
            _appliedViewId = null;
            ActiveView = null;
            return await base.TryShowViewAsync(shouldShow);
        }

        if (viewId != _appliedViewId || _showingView is { IsCompleted: true, IsCompletedSuccessfully: false })
        {
            _appliedViewId = viewId;
            _showingView = TryShowNamedViewAsync(viewId);
        }
        else if (shouldShow)
            ShowNamedView();

        return await _showingView;
    }

    /// <summary>
    ///     Reads the page's default and the named view it shows again, once either has been saved. Keeps the view the page moved to
    ///     while the read was pending, and drops a read that answers after the address has moved on.
    /// </summary>
    protected async Task ReadDefaultAsync()
    {
        SavedViewTarget page = Target;
        if (!await TryReadDefaultAsync() || ActiveView is not { } active)
            return;

        SavedViewSummary? read = await Views.TryGetViewAsync(page, active.Id);
        if (Target == page && ReferenceEquals(ActiveView, active))
            ActiveView = read;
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
        if (await TryReadDefaultAsync())
            await ResetAsync(Baseline);
    }

    /// <summary>Puts the page back as the named view it shows holds it.</summary>
    protected Task ResetToActiveViewAsync() => ResetAsync(ActiveView!.Settings);

    protected override void Show(SavedViewSettings settings)
    {
        Ordering = settings.Ordering;
        Filter = settings.Where;
        _parsedText = FilterAddress.Write(settings.Where);
    }

    /// <summary>The address of this page showing <paramref name="settings" /> and the named view it shows, keeping what else the address holds.</summary>
    protected sealed override string AddressOf(SavedViewSettings settings)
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
        [SortAddress.QUERY] = settings.Ordering == TaskOrdering.NONE ? null : SortAddress.Write(settings.Ordering),
    };

    /// <summary>Orders the page by <paramref name="sort" /> and names it in the address.</summary>
    protected Task SortAsync(TaskSort sort) => OrderAsync(new TaskOrdering(sort, sort != TaskSort.Position && IsSortDescending));

    protected Task SortDescendingAsync(bool isDescending) => OrderAsync(Ordering with { IsDescending = isDescending });

    /// <summary>Orders the page as <paramref name="ordering" /> says and names that in the address.</summary>
    protected Task OrderAsync(TaskOrdering ordering)
    {
        Ordering = ordering;
        return MoveToAsync(Navigation.GetUriWithQueryParameter(SortAddress.QUERY, SortAddress.Write(ordering)));
    }

    /// <summary><paramref name="address" /> keeping the filter, sort and named view the page shows.</summary>
    protected string WithPageState(string address) => address.WithFilter(Where).WithSort(SortText).WithNamedView(NamedView);

    /// <summary>Writes <paramref name="filter" /> into the page's address, in place of the one there.</summary>
    protected void WriteFilter(string? filter) => Navigation.Replace(Spelled(Navigation.GetUriWithQueryParameter(FilterAddress.QUERY, filter)));

    /// <summary><paramref name="address" />, written for what the page shows, naming that where an address without a word of it opens something else.</summary>
    protected virtual string Spelled(string address) => address;

    /// <summary>Reads the named view with <paramref name="viewId" /> and shows it, or the default once it is gone, unless the address names something else.</summary>
    /// <returns>Whether the address still names the view.</returns>
    private async Task<bool> TryShowNamedViewAsync(long viewId)
    {
        object named = Named;
        SavedViewSummary? view = await Views.TryGetViewAsync(Target, viewId);
        if (HasMovedOn(named))
            return false;

        ActiveView = view;
        IsViewGone = view is null;
        ShowNamedView();
        return true;
    }

    /// <summary>Shows the page by the named view it read, or by its default once that is gone, unless the address names something else.</summary>
    private void ShowNamedView()
    {
        SavedViewSettings? saved = ActiveView is null ? Default?.View?.Settings : ActiveView.Settings;
        if (saved is not null && !IsAddressNaming)
            ShowAndNavigate(saved);
        else if (IsViewGone)
            NavigateAfterRender(AddressOf(Current));
    }

    /// <summary>Orders the page by its default, or in its own order when it has none or the address names something else.</summary>
    private void ApplyOwnSort()
    {
        SavedViewSettings? saved = IsAddressNaming ? null : Default?.View?.Settings;
        Ordering = saved?.Ordering ?? TaskOrdering.NONE;
    }
}
