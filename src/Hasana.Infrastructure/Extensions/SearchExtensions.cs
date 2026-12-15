using System.Linq.Expressions;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the rows whose search text has a word of a search.</summary>
internal static class SearchExtensions
{
    private const string TEXT_CONFIG = "english";
    private const string PREFIX_OF_ANY = ":*";
    private const string EITHER = " | ";
    private const string ANY_TEXT = "%";

    /// <summary>
    ///     The rows whose <paramref name="text" /> has <paramref name="term" />: a word that starts with it once English word forms and accents
    ///     are folded, or any text that holds it.
    /// </summary>
    public static IQueryable<T> Matching<T>(this IQueryable<T> rows, Expression<Func<T, string>> text, SearchTerm term)
    {
        string query = string.Join(EITHER, term.Variants.Select(variant => variant + PREFIX_OF_ANY));
        string first = term.Variants[0];
        string last = term.Variants[^1];
        Expression<Func<string, bool>> matches = value =>
            EF.Functions.ToTsVector(TEXT_CONFIG, SearchFunctions.Unaccent(value)).Matches(EF.Functions.ToTsQuery(TEXT_CONFIG, SearchFunctions.Unaccent(query)))
            || EF.Functions.ILike(SearchFunctions.Unaccent(value), ANY_TEXT + SearchFunctions.Unaccent(first) + ANY_TEXT)
            || EF.Functions.ILike(SearchFunctions.Unaccent(value), ANY_TEXT + SearchFunctions.Unaccent(last) + ANY_TEXT);
        return rows.WherePart(text, matches);
    }
}
