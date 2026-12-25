using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Application.Filtering;
using Hasana.Application.Search;

namespace Hasana.Infrastructure.Agents;

/// <summary>Reads what an agent sends as a search: the query of a search link, or the words as they are typed.</summary>
internal static class AgentSearchQueries
{
    private static readonly Regex LINK_QUERY = new(@"^(\?|(q|filter|scope|kind)=)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    ///     The search <paramref name="text" /> holds: a link's query string when it starts with <c>?</c> or <c>q=</c>, else words with typed operators, among them <c>form:</c> with the id of a Form.
    /// </summary>
    public static SearchQuery Read(string text) =>
        WithForms(LINK_QUERY.IsMatch(text.TrimStart()) ? SearchAddress.Read(text.Trim()) : SearchAddress.Read(new SearchAddressParts(text, null, null, null)));

    /// <summary><paramref name="query" /> with the ids of Forms typed in its words as conditions of its filter of tasks.</summary>
    private static SearchQuery WithForms(SearchQuery query)
    {
        if (query.Where?.Of == FilterOf.Projects)
            return query;

        string words = query.Text;
        List<FilterCondition> conditions = new();
        foreach (SearchToken token in SearchOperators.Tokens(words, SearchOperators.EnglishNames).Where(token => token.Operator == SearchOperator.Form).Reverse())
        {
            if (!long.TryParse(token.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long formId))
                continue;

            conditions.Insert(0, TypedConditions.Tasks.ConditionOf(SearchOperator.Form, formId));
            words = SearchOperators.Without(words, token);
        }

        return conditions.Count == 0 ? query : query with { Text = words, Where = new SearchTyped(words, conditions).Within(query.Where) };
    }
}
