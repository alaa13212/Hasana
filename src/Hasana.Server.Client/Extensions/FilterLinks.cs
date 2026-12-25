using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;

namespace Hasana.Server.Client.Extensions;

/// <summary>Carries a page's filter, sort and shared view along its links.</summary>
public static class FilterLinks
{
    /// <summary><paramref name="address" /> keeping the filter written as <paramref name="filter" />; unchanged when there is none.</summary>
    public static string WithFilter(this string address, string? filter) =>
        string.IsNullOrEmpty(filter) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{FilterAddress.QUERY}={Uri.EscapeDataString(filter)}";

    /// <summary><paramref name="address" /> keeping the sort written as <paramref name="sort" />; unchanged when there is none.</summary>
    public static string WithSort(this string address, string? sort) =>
        string.IsNullOrEmpty(sort) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{SortAddress.QUERY}={Uri.EscapeDataString(sort)}";

    /// <summary><paramref name="address" /> keeping the shared view with <paramref name="viewId" />; unchanged when there is none.</summary>
    public static string WithNamedView(this string address, long? viewId) =>
        viewId is null ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{NamedViewAddress.QUERY}={viewId}";

    /// <summary><paramref name="address" /> of a Calendar view showing the tasks <paramref name="filter" /> lets through; unchanged when none is picked.</summary>
    public static string WithShow(this string address, TaskFilter? filter) =>
        filter is null ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{ProjectLink.SHOW_QUERY}={LayoutAddress.WriteShow(filter)}";
}
