using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Server.Client.Extensions;

/// <summary>Carries a page's filter, sort and shared view along its links.</summary>
public static class FilterLinks
{
    /// <summary><paramref name="address" /> keeping the filter written as <paramref name="filter" />; unchanged when there is none.</summary>
    public static string WithFilter(this string address, string? filter) =>
        address.WithQuery(FilterAddress.QUERY, filter);

    /// <summary><paramref name="address" /> keeping the sort written as <paramref name="sort" />; unchanged when there is none.</summary>
    public static string WithSort(this string address, string? sort) =>
        address.WithQuery(SortAddress.QUERY, sort);

    /// <summary><paramref name="address" /> keeping the shared view with <paramref name="viewId" />; unchanged when there is none.</summary>
    public static string WithNamedView(this string address, long? viewId) =>
        address.WithQuery(NamedViewAddress.QUERY, viewId?.ToInvariantString());

    /// <summary><paramref name="address" /> of a view showing the tasks <paramref name="filter" /> lets through; unchanged when none is picked.</summary>
    public static string WithShow(this string address, TaskFilter? filter) =>
        address.WithQuery(ProjectLink.SHOW_QUERY, LayoutAddress.WriteShow(filter));

    /// <summary><paramref name="address" /> with <paramref name="value" /> under <paramref name="name" /> in its query; unchanged when there is none.</summary>
    public static string WithQuery(this string address, string name, string? value) =>
        string.IsNullOrEmpty(value) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{name}={Uri.EscapeDataString(value)}";
}
