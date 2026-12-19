using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page with a saved default and shared views: shows them when the address names nothing, and goes back to them on Reset.</summary>
public abstract class DefaultedPageBase : FilteredPageBase
{
    private object? _defaultKey;
    private long? _appliedViewId;

    /// <summary>The sort order as the address writes it; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = SortAddress.QUERY)]
    public string? SortText { get; set; }

    /// <summary>The id of the shared view the address names; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = NamedViewAddress.QUERY)]
    public long? NamedView { get; set; }

    /// <summary>The page's default as the server holds it; null while it is not read.</summary>
    protected PageDefault? Default { get; private set; }

    /// <summary>The shared view the page shows, as the server holds it; null while the page shows none.</summary>
    protected SavedViewSummary? ActiveView { get; private set; }

    /// <summary>Whether the address named a shared view that is gone, so the page opened on its default.</summary>
    protected bool IsViewGone { get; private set; }

    /// <summary>The page the default belongs to.</summary>
    protected abstract SavedViewTarget Target { get; }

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

    /// <summary>Reads the page's default and the shared view it shows again, once either has been saved.</summary>
    protected async Task ReadDefaultAsync()
    {
        Default = await Views.TryGetDefaultAsync(Target);
        if (ActiveView is { } active)
            ActiveView = await Views.TryGetViewAsync(Target, active.Id);
    }

    /// <summary>
    ///     Reads the default the first time the page shows <paramref name="key" /> and the shared view whenever the address names another,
    ///     and shows the page by it unless the address names something else. A shared view that is gone opens the default.
    /// </summary>
    protected async Task ApplyDefaultOnceAsync(object key)
    {
        bool isNewPage = !Equals(_defaultKey, key);
        if (isNewPage)
        {
            _defaultKey = key;
            _appliedViewId = null;
            ActiveView = null;
            IsViewGone = false;
            await ReadDefaultAsync();
        }

        if (NamedView is not { } viewId)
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
        ActiveView = await Views.TryGetViewAsync(Target, viewId);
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

    /// <summary>Leaves the shared view the page shows, for the default.</summary>
    protected async Task LeaveViewAsync()
    {
        ActiveView = null;
        _appliedViewId = null;
        IsViewGone = false;
        await ReadDefaultAsync();
        await ResetAsync(Default?.View?.Settings ?? Fallback);
    }

    /// <summary>Puts the page back as the shared view it shows holds it.</summary>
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

    /// <summary>The address of this page showing <paramref name="settings" /> and the shared view it shows, keeping what else the address holds.</summary>
    protected virtual string AddressOf(SavedViewSettings settings)
    {
        Dictionary<string, object?> query = QueryOf(settings);
        query[NamedViewAddress.QUERY] = ActiveView?.Id;
        return Navigation.GetUriWithQueryParameters(query);
    }

    /// <summary>The address of this page showing the shared view with <paramref name="viewId" /> alone, keeping what else the address holds.</summary>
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

    /// <summary><paramref name="address" /> keeping the filter, sort and shared view the page shows.</summary>
    protected string WithPageState(string address) => address.WithFilter(Where).WithSort(SortText).WithNamedView(NamedView);

    /// <summary>Orders the page by <paramref name="sort" /> without naming it in the address.</summary>
    protected void ApplySort(TaskSort sort, bool isDescending)
    {
        Sort = sort;
        IsSortDescending = isDescending;
    }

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
