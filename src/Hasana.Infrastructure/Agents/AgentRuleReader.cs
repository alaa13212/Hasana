using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentRuleReader(HasanaDbContext db, IRichText richText, IRuleService rules) : IAgentRuleReader
{
    public async Task<AgentRules> ListRulesAsync(long? projectId, long? teamId, CancellationToken cancellationToken)
    {
        if (projectId is null == teamId is null)
            throw new RefusedException(Refusal.AgentRulesNeedProjectOrTeam);

        return AgentRules.From(await ReadAsync(new RuleHolder(projectId, teamId), cancellationToken));
    }

    public async Task<AgentPage<AgentRuleRun>> ListRunsAsync(long ruleId, string? cursor, CancellationToken cancellationToken)
    {
        int offset = AgentCursor.Read(cursor);
        if (offset >= RuleRunsQuery.MAX_RUNS)
            throw new RefusedException(Refusal.InvalidAgentPage);

        RuleHolder holder = await db.Rules.OfProjectsAndIntakes().Where(rule => rule.Id == ruleId).Select(rule => (RuleHolder?)new RuleHolder(rule.ProjectId, rule.TeamId)).SingleOrDefaultAsync(cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownRule);
        RuleRunList list = await rules.GetRunsAsync(new RuleRunsQuery { RuleId = ruleId, Pages = offset / RuleRunsQuery.PAGE_SIZE + 1 }, cancellationToken);
        List<RuleRunView> page = list.Runs.Skip(offset).ToList();
        ProjectRules held = await ReadAsync(holder, cancellationToken);
        RuleChoices choices = (held.Rules.FirstOrDefault(rule => rule.Id == ruleId) is { } read ? held.Choices.For(read) : held.Choices).With(list.Names);
        AgentRuleRunReadout readout = new(choices, await NameCommentsAsync(page, cancellationToken));
        int next = offset + page.Count;
        return new AgentPage<AgentRuleRun>(page.Select(run => AgentRuleRun.From(run, readout)).ToList(),
            page.Count > 0 && next < Math.Min(list.Total, RuleRunsQuery.MAX_RUNS) ? next.ToString(CultureInfo.InvariantCulture) : null, list.Total);
    }

    private Task<ProjectRules> ReadAsync(RuleHolder holder, CancellationToken cancellationToken) =>
        holder.TeamId is { } teamId ? rules.GetIntakeRulesAsync(teamId, cancellationToken) : rules.GetRulesAsync(holder.ProjectId!.Value, cancellationToken);

    /// <summary>What an agent reads for each stored comment of the actions of <paramref name="runs" />.</summary>
    private async Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleRunView> runs, CancellationToken cancellationToken)
    {
        string[] comments = runs.SelectMany(run => run.Actions).Select(action => action.Effect?.Comment).OfType<string>().Distinct().ToArray();
        return comments.Zip(await richText.NameAllForAgentAsync(comments, isAddressKept: false, cancellationToken)).ToDictionary(pair => pair.First, pair => pair.Second);
    }
}
