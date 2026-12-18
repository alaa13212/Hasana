using Hasana.Application.Search;

namespace Hasana.Application.Agents;

/// <summary>What an agent's search asks: the query of a search link, the kind to page through and the cursor of its next page.</summary>
/// <param name="Query">The words, with typed operators such as <c>assignee:me</c>, or the query string of a search link.</param>
/// <param name="Kind">The kind to list up to 100 results of, 50 at a time; none for the first few of each kind.</param>
public sealed record AgentSearchRequest(string Query, SearchKind? Kind = null, string? Cursor = null);
