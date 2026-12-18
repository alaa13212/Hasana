using System.Text.RegularExpressions;
using Hasana.Application.Search;

namespace Hasana.Infrastructure.Agents;

/// <summary>Reads what an agent sends as a search: the query of a search link, or the words as they are typed.</summary>
internal static class AgentSearchQueries
{
    private static readonly Regex LINK_QUERY = new(@"^(\?|(q|filter|scope|kind)=)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The search <paramref name="text" /> holds: a link's query string when it starts with <c>?</c> or <c>q=</c>, else words with typed operators.</summary>
    public static SearchQuery Read(string text) =>
        LINK_QUERY.IsMatch(text.TrimStart()) ? SearchAddress.Read(text.Trim()) : SearchAddress.Read(new SearchAddressParts(text, null, null, null));
}
