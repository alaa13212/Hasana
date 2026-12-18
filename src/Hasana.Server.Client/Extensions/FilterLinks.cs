using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Extensions;

/// <summary>Carries a page's filter and sort along its links.</summary>
public static class FilterLinks
{
    /// <summary><paramref name="address" /> keeping the filter written as <paramref name="filter" />; unchanged when there is none.</summary>
    public static string WithFilter(this string address, string? filter) =>
        string.IsNullOrEmpty(filter) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{FilterAddress.QUERY}={Uri.EscapeDataString(filter)}";

    /// <summary><paramref name="address" /> keeping the sort written as <paramref name="sort" />; unchanged when there is none.</summary>
    public static string WithSort(this string address, string? sort) =>
        string.IsNullOrEmpty(sort) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{SortAddress.QUERY}={Uri.EscapeDataString(sort)}";
}
