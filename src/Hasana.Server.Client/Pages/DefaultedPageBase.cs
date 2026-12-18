using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page with a saved default: shows it when the address names nothing, and goes back to it on Reset to default.</summary>
public abstract class DefaultedPageBase : FilteredPageBase
{
    private object? _defaultKey;

    /// <summary>The sort order as the address writes it; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = SortAddress.QUERY)]
    public string? SortText { get; set; }

    /// <summary>The page's default as the server holds it; null while it is not read.</summary>
    protected PageDefault? Default { get; private set; }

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

    /// <summary>Reads the page's default again, once it has been saved.</summary>
    protected async Task ReadDefaultAsync() => Default = await Views.TryGetDefaultAsync(Target);

    /// <summary>Reads the default the first time the page shows <paramref name="key" />, and shows the page by it unless the address names something.</summary>
    protected async Task ApplyDefaultOnceAsync(object key)
    {
        if (Equals(_defaultKey, key))
            return;

        _defaultKey = key;
        await ReadDefaultAsync();
        if (Default?.View is not { } view || IsAddressNaming)
            return;

        Show(view.Settings);
        NavigateAfterRender(AddressOf(view.Settings));
    }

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

    /// <summary>The address of this page showing <paramref name="settings" />, keeping what else the address holds.</summary>
    protected virtual string AddressOf(SavedViewSettings settings) => Navigation.GetUriWithQueryParameters(QueryOf(settings));

    /// <summary>The query parameters that put <paramref name="settings" /> in the address, a null one taking its parameter out.</summary>
    protected virtual Dictionary<string, object?> QueryOf(SavedViewSettings settings) => new()
    {
        [FilterAddress.QUERY] = FilterAddress.Write(settings.Where),
        [SortAddress.QUERY] = settings.Sort == TaskSort.Position && !settings.IsSortDescending ? null : SortAddress.Write(settings.Sort, settings.IsSortDescending),
    };

    /// <summary>Orders the page by <paramref name="sort" />, naming it in the address so that the page keeps it over its default.</summary>
    protected Task SortAsync(TaskSort sort) => ChangeSortAsync(sort, sort != TaskSort.Position && IsSortDescending);

    protected Task SortDescendingAsync(bool isDescending) => ChangeSortAsync(Sort, isDescending);

    /// <summary><paramref name="address" /> keeping the filter and sort the page shows.</summary>
    protected string WithPageState(string address) => address.WithFilter(Where).WithSort(SortText);

    /// <summary>Orders the page by <paramref name="sort" /> without naming it in the address.</summary>
    protected void ApplySort(TaskSort sort, bool isDescending)
    {
        Sort = sort;
        IsSortDescending = isDescending;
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
