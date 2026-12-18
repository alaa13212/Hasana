using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Extensions;

/// <summary>Carries a page's filter along its links.</summary>
public static class FilterLinks
{
    /// <summary><paramref name="address" /> keeping the filter written as <paramref name="filter" />; unchanged when there is none.</summary>
    public static string WithFilter(this string address, string? filter) =>
        string.IsNullOrEmpty(filter) ? address : $"{address}{(address.Contains('?') ? '&' : '?')}{FilterAddress.QUERY}={Uri.EscapeDataString(filter)}";
}
