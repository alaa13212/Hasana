using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleAccess(HasanaDbContext db, IProjectAccess projects, IProjectActivityLog activity, ITeamPolicyLog policies, ICurrentSession session) : IRuleAccess
{
    public async Task<RulePlace> ReadAsync(RuleHolder holder, CancellationToken cancellationToken)
    {
        if (holder.PersonId is { } personId)
        {
            if (session.IsAgent || personId != session.PersonId)
                throw new RefusedException(Refusal.UnknownRule);

            return new RulePlace(null, null, await db.People.AsNoTracking().SingleAsync(person => person.Id == personId, cancellationToken), true);
        }

        if (holder.TeamId is { } teamId)
        {
            Team team = await db.Teams.AsNoTracking().SingleOrDefaultAsync(item => item.Id == teamId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownTeam);
            return new RulePlace(null, team, null, !session.IsAgent && await projects.CanDispatchAsync(teamId, cancellationToken));
        }

        Project project = await projects.RequireReadAsync(holder.ProjectId ?? 0, cancellationToken);
        return new RulePlace(project, null, null, !session.IsAgent && await projects.CanWorkAsync(project.TeamId, cancellationToken));
    }

    public async Task RequireChangeAsync(RuleHolder holder, CancellationToken cancellationToken)
    {
        if (!(await ReadAsync(holder, cancellationToken)).CanChange)
            throw new RefusedException(Refusal.RuleChangeNotAllowed);
    }

    public async Task RecordAsync(RuleNews news, CancellationToken cancellationToken)
    {
        Rule rule = news.Rule;
        if (rule.Holder.IsPerson)
            return;

        if (rule.TeamId is { } teamId)
        {
            (string[] from, string[] to) = ValuesOf(news);
            await policies.RecordAsync(new PolicyEdit(teamId, TeamPolicy.IntakeRules, from, to), cancellationToken);
            return;
        }

        activity.Record(rule.ProjectId!.Value, new ProjectActivityChange(news.Kind) { ToLabelOrName = rule.Name });
    }

    /// <summary>The Rule before and after <paramref name="news" />, as the policy change list keeps them.</summary>
    private static (string[] From, string[] To) ValuesOf(RuleNews news)
    {
        IntakeRuleRecord now = IntakeRuleRecord.From(news.Rule);
        return news.Kind switch
        {
            ProjectActivityKind.RuleMade => ([], now.ToValues()),
            ProjectActivityKind.RuleDeleted => (now.ToValues(), []),
            ProjectActivityKind.RuleSwitchedOn or ProjectActivityKind.RuleSwitchedOff => ((now with { IsOn = !now.IsOn }).ToValues(), now.ToValues()),
            ProjectActivityKind.RuleChanged => ((now with { Name = news.NameBefore ?? now.Name }).ToValues(), (now with { IsEdited = true }).ToValues()),
            _ => throw new InvalidOperationException($"No news of a Rule is of kind {news.Kind}."),
        };
    }
}
