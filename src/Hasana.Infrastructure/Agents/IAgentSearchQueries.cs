using Hasana.Application.Refusals;
using Hasana.Application.Search;

namespace Hasana.Infrastructure.Agents;

/// <summary>Reads what an agent sends as a search: the query of a search link, or the words as they are typed.</summary>
internal interface IAgentSearchQueries
{
    /// <summary>
    ///     The search <paramref name="text" /> holds: a link's query string when it starts with <c>?</c> or <c>q=</c>, else words with typed operators, among them <c>form:</c> with the id of a Form.
    ///     Refuses with <see cref="Refusal.UnknownForm" /> a typed id of none that the person may see named, and with <see cref="Refusal.ReportNotForAgents" /> a link with the number of a Report.
    /// </summary>
    Task<SearchQuery> ReadAsync(string text, CancellationToken cancellationToken);
}
