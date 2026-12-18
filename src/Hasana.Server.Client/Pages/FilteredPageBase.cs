using Hasana.Application.Filtering;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page whose address holds the filter builder's conditions.</summary>
public abstract class FilteredPageBase : ActingComponentBase
{
    private string? _parsedText;
    private string? _addressAfterRender;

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

    protected override void OnAfterRender(bool firstRender)
    {
        if (_addressAfterRender is not { } address)
            return;

        _addressAfterRender = null;
        Navigation.NavigateTo(address, replace: true);
    }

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

    /// <summary>Shows <paramref name="filter" /> as the filter now, without reading the page again when its address later holds it.</summary>
    protected void ApplyFilter(FilterGroup? filter)
    {
        Filter = filter;
        _parsedText = FilterAddress.Write(filter);
    }

    /// <summary>Replaces the page's address with <paramref name="address" /> once the page has shown.</summary>
    protected void NavigateAfterRender(string address) => _addressAfterRender = address;

    /// <summary>The page's address holding <paramref name="filter" /> in place of its filter.</summary>
    protected string AddressWith(FilterGroup? filter) => Navigation.GetUriWithQueryParameter(FilterAddress.QUERY, FilterAddress.Write(filter));

    /// <summary>Writes <paramref name="filter" /> into the page's address, in place of the one there.</summary>
    protected virtual void WriteFilter(string? filter) => Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(FilterAddress.QUERY, filter), replace: true);
}
