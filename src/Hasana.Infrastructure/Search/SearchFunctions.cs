using NpgsqlTypes;

namespace Hasana.Infrastructure.Search;

/// <summary>The database functions search calls.</summary>
internal static class SearchFunctions
{
    /// <summary>The name of the function that takes accents off Latin letters, which the indexes use too.</summary>
    public const string UNACCENT_NAME = "hasana_unaccent";

    /// <summary>The name of the function that reads typed words as a query.</summary>
    public const string PREFIX_QUERY_NAME = "hasana_prefix_query";

    /// <summary>The text of <paramref name="text" /> without accents on its Latin letters.</summary>
    public static string Unaccent(string text) => throw new NotSupportedException("Runs in the database.");

    /// <summary>The query for a word that starts with any of <paramref name="words" />, separated by spaces, whatever letters they hold.</summary>
    public static NpgsqlTsQuery PrefixQuery(string words) => throw new NotSupportedException("Runs in the database.");
}
