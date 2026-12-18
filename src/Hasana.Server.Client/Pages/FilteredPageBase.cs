using Hasana.Application.Filtering;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page whose address holds the filter builder's conditions.</summary>
public abstract class FilteredPageBase : ActingComponentBase
{
    private string? _parsedText;

    /// <summary>The filter builder's conditions as the address writes them; null for none.</summary>
    [Parameter, SupplyParameterFromQuery(Name = FilterAddress.QUERY)]
    public string? Where { get; set; }

    /// <summary>The filter <see cref="Where" /> names; null for none.</summary>
    protected FilterGroup? Filter { get; private set; }

    /// <summary>Whether the address holds a filter that can be run.</summary>
    protected bool IsFiltered => Filter is not null;

    /// <summary>Whether the last parameters brought another filter.</summary>
    protected bool IsFilterChanged { get; private set; }

    [Inject]
    protected NavigationManager Navigation { get; set; } = null!;

    protected override Task OnParametersSetAsync()
    {
        IsFilterChanged = _parsedText != Where;
        if (IsFilterChanged)
        {
            _parsedText = Where;
            Filter = FilterAddress.Read(Where);
        }

        return base.OnParametersSetAsync();
    }

    /// <summary>Shows <paramref name="filter" /> as the filter now, so a page that puts one there itself reads again only once its address changes.</summary>
    protected void ApplyFilter(FilterGroup? filter)
    {
        Filter = filter;
        _parsedText = FilterAddress.Write(filter);
    }

    /// <summary>Writes <paramref name="filter" /> into the page's address, in place of the one there.</summary>
    protected virtual void WriteFilter(string? filter) => Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(FilterAddress.QUERY, filter), replace: true);
}
