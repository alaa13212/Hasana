using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentSearchQueries(HasanaDbContext db, IVisibility visibility) : IAgentSearchQueries
{
    private static readonly Regex LINK_QUERY = new(@"^(\?|(q|filter|scope|kind|report)=)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public Task<SearchQuery> ReadAsync(string text, CancellationToken cancellationToken)
    {
        SearchQuery query = LINK_QUERY.IsMatch(text.TrimStart()) ? SearchAddress.Read(text.Trim()) : SearchAddress.Read(new SearchAddressParts(text, null, null, null));
        return query.Report is null ? WithFormsAsync(query, cancellationToken) : throw new RefusedException(Refusal.ReportNotForAgents);
    }

    /// <summary><paramref name="query" /> with the ids of Forms typed in its words as conditions of its filter of tasks; refuses an id of none that the person may see named.</summary>
    private async Task<SearchQuery> WithFormsAsync(SearchQuery query, CancellationToken cancellationToken)
    {
        if (query.Where?.Of == FilterOf.Projects)
            return query;

        string words = query.Text;
        List<long> formIds = new();
        foreach (SearchToken token in SearchOperators.Tokens(words, SearchOperators.EnglishNames).Where(token => token.Operator == SearchOperator.Form).Reverse())
        {
            if (!long.TryParse(token.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long formId))
                continue;

            formIds.Insert(0, formId);
            words = SearchOperators.Without(words, token);
        }

        if (formIds.Count == 0)
            return query;

        await RequireNamedAsync(formIds.Distinct().ToArray(), cancellationToken);
        List<FilterCondition> conditions = formIds.Select(formId => TypedConditions.Tasks.ConditionOf(SearchOperator.Form, formId)).ToList();
        return query with { Text = words, Where = new SearchTyped(words, conditions).Within(query.Where) };
    }

    private async Task RequireNamedAsync(long[] formIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (await db.Forms.Where(Form.IsNamedTo(scope)).CountAsync(form => formIds.Contains(form.Id), cancellationToken) != formIds.Length)
            throw new RefusedException(Refusal.UnknownForm);
    }
}
