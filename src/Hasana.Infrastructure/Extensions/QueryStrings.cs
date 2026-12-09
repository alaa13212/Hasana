namespace Hasana.Infrastructure.Extensions;

/// <summary>Builds the query strings of addresses.</summary>
internal static class QueryStrings
{
    /// <summary><paramref name="address" /> with <paramref name="parameters" /> added to its query, each value escaped.</summary>
    public static string Append(string address, params IEnumerable<(string Name, string Value)> parameters)
    {
        string query = string.Join('&', parameters.Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"));
        return address + (address.Contains('?') ? '&' : '?') + query;
    }
}
