using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Extensions;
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

        ProjectRules read = await ReadAsync(teamId is { } intakeOf ? RuleHolder.OfIntake(intakeOf) : RuleHolder.OfProject(projectId!.Value), cancellationToken);
        return AgentRules.From(new AgentRulesReadout(read, await NameCommentsAsync(read.Rules.SelectMany(rule => rule.ActionsInside()), cancellationToken)));
    }

    public async Task<AgentPage<AgentRuleRun>> ListRunsAsync(long ruleId, string? cursor, CancellationToken cancellationToken)
    {
        int offset = AgentCursor.Read(cursor);
        if (offset >= RuleRunsQuery.MAX_RUNS)
            throw new RefusedException(Refusal.InvalidAgentPage);

        Rule rule = await db.Rules.OfProjectsAndIntakes().AsNoTracking().SingleOrDefaultAsync(item => item.Id == ruleId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownRule);
        RuleRunList list = await rules.GetRunsAsync(new RuleRunsQuery { RuleId = ruleId, Pages = offset / RuleRunsQuery.PAGE_SIZE + 1 }, cancellationToken);
        List<RuleRunView> page = list.Runs.Skip(offset).ToList();
        ProjectRules held = await ReadAsync(rule.Holder, cancellationToken);
        RuleChoices choices = (held.Rules.FirstOrDefault(item => item.Id == ruleId) is { } read ? held.Choices.For(read) : held.Choices).With(list.Names);
        AgentRuleRunReadout readout = new(choices, list.ConditionNames, await NameCommentsAsync(page.SelectMany(run => run.Actions).Select(action => action.Effect).OfType<RuleEffect>(), cancellationToken));
        int next = offset + page.Count;
        return new AgentPage<AgentRuleRun>(page.Select(run => AgentRuleRun.From(run, readout)).ToList(),
            page.Count > 0 && next < Math.Min(list.Total, RuleRunsQuery.MAX_RUNS) ? next.ToString(CultureInfo.InvariantCulture) : null, list.Total);
    }

    private Task<ProjectRules> ReadAsync(RuleHolder holder, CancellationToken cancellationToken) =>
        holder.TeamId is { } teamId ? rules.GetIntakeRulesAsync(teamId, cancellationToken) : rules.GetRulesAsync(holder.ProjectId!.Value, cancellationToken);

    /// <summary>What an agent reads for each stored comment of <paramref name="effects" />.</summary>
    private async Task<IReadOnlyDictionary<string, string>> NameCommentsAsync(IEnumerable<RuleEffect> effects, CancellationToken cancellationToken)
    {
        string[] comments = effects.Select(effect => effect.Comment).OfType<string>().Distinct().ToArray();
        return comments.Zip(await richText.NameAllForAgentAsync(comments, isAddressKept: false, cancellationToken)).ToDictionary(pair => pair.First, pair => pair.Second);
    }
}
