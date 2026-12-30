using System.ComponentModel;
using Hasana.Application.Search;

namespace Hasana.Application.Agents;

/// <summary>What an agent's search asks: the query of a search link, the kind to page through and the cursor of its next page.</summary>
/// <param name="Query">The words, with typed operators such as <c>assignee:me</c>, or the query string of a search link.</param>
/// <param name="Kind">The kind to page through, 50 at a time, every match reachable; none for the first few of each kind, with how many there are.</param>
public sealed record AgentSearchRequest(
    [property: Description("Words, typed operators, or the query string of a search link.")]
    string Query,
    [property: Description("The one kind to list in full; none for the first few of each.")]
    SearchKind? Kind = null,
    [property: Description("The nextCursor of the last page; none for the first. Only with a kind.")]
    string? Cursor = null);
