using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the rows whose search text has a word of a search.</summary>
internal static class SearchExtensions
{
    private const string TEXT_CONFIG = "hasana_english";
    private const string ANY_TEXT = "%";
    private const char VARIANT_SEPARATOR = ' ';
    private const int MIN_PART_LENGTH = 3;

    /// <summary>The rows whose <paramref name="text" /> has <paramref name="term" />, as <see cref="Matches{T}" /> says.</summary>
    public static IQueryable<T> Matching<T>(this IQueryable<T> rows, Expression<Func<T, string>> text, SearchTerm term) => rows.Where(Matches(text, term));

    /// <summary>The rows whose <paramref name="text" /> has every one of <paramref name="terms" />.</summary>
    public static IQueryable<T> MatchingAll<T>(this IQueryable<T> rows, Expression<Func<T, string>> text, IReadOnlyList<SearchTerm> terms) => rows.Where(MatchesAll(text, terms));

    /// <summary>The rows whose search text has every one of <paramref name="terms" />, by name; with no terms, all of them.</summary>
    public static IQueryable<T> NamedWith<T>(this IQueryable<T> rows, IReadOnlyList<SearchTerm> terms) where T : class, INamed, ISearchable =>
        (terms.Count == 0 ? rows : rows.MatchingAll(row => row.SearchText, terms)).OrderBy(row => row.Name).ThenBy(row => row.Id);

    /// <summary>The tasks the <paramref name="scope" /> may read whose name has every word a search for <paramref name="text" /> looks for; with no words, all of them.</summary>
    public static IQueryable<TaskItem> ReadableNamed(this IQueryable<TaskItem> tasks, ReadScope scope, string text)
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(text);
        IQueryable<TaskItem> readable = tasks.Where(scope.Tasks);
        return terms.Count == 0 ? readable : readable.MatchingAll(task => task.NameSearchText, terms);
    }

    /// <summary>
    ///     Whether the <paramref name="text" /> of a row has <paramref name="term" />: a word that starts with it once English word forms
    ///     and accents are folded, or, for a typed word of at least three letters, any text that holds it, which the trigram index finds.
    /// </summary>
    public static Expression<Func<T, bool>> Matches<T>(Expression<Func<T, string>> text, SearchTerm term)
    {
        string query = string.Join(VARIANT_SEPARATOR, term.Variants);
        string typed = term.Variants[0];
        Expression<Func<string, bool>> startsWord = value =>
            EF.Functions.ToTsVector(TEXT_CONFIG, SearchFunctions.Unaccent(value)).Matches(SearchFunctions.PrefixQuery(query));
        Expression<Func<string, bool>> startsOrHoldsWord = value =>
            EF.Functions.ToTsVector(TEXT_CONFIG, SearchFunctions.Unaccent(value)).Matches(SearchFunctions.PrefixQuery(query))
            || EF.Functions.ILike(SearchFunctions.Unaccent(value), ANY_TEXT + SearchFunctions.Unaccent(typed) + ANY_TEXT);
        return Expression.Lambda<Func<T, bool>>(Expression.Invoke(typed.Length < MIN_PART_LENGTH ? startsWord : startsOrHoldsWord, text.Body), text.Parameters);
    }

    /// <summary>Whether the <paramref name="text" /> of a row has any of <paramref name="terms" />.</summary>
    public static Expression<Func<T, bool>> MatchesAny<T>(Expression<Func<T, string>> text, IReadOnlyList<SearchTerm> terms) =>
        terms.Select(term => Matches(text, term)).Aggregate((any, one) => Expression.Lambda<Func<T, bool>>(Expression.OrElse(any.Body, one.Body), text.Parameters));

    /// <summary>Whether the <paramref name="text" /> of a row has every one of <paramref name="terms" />.</summary>
    public static Expression<Func<T, bool>> MatchesAll<T>(Expression<Func<T, string>> text, IReadOnlyList<SearchTerm> terms) =>
        terms.Select(term => Matches(text, term)).Aggregate((all, one) => Expression.Lambda<Func<T, bool>>(Expression.AndAlso(all.Body, one.Body), text.Parameters));
}
