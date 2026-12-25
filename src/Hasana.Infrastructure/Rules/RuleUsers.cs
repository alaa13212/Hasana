using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleUsers(HasanaDbContext db) : IRuleUsers
{
    public async Task<IReadOnlyList<RuleUser>> FindAsync(NamedThings things, CancellationToken cancellationToken)
    {
        if (things.Ids.Count == 0)
            return [];

        List<Rule> rules = await MayName(things).AsNoTracking().AsSplitQuery().Include(rule => rule.Project).Include(rule => rule.Actions).Include(rule => rule.Seats)
            .OrderBy(rule => rule.Project.Name).ThenBy(rule => rule.ProjectId).ThenBy(rule => rule.Position).ThenBy(rule => rule.Id).ToListAsync(cancellationToken);
        return rules.Select(rule => new RuleUser(rule, RuleUses.Of(rule, cancellationToken).Where(things.Include).ToList())).Where(user => user.Uses.Count > 0).ToList();
    }

    /// <summary>The standing Rules that name one of <paramref name="things" />, and some more: those whose conditions or comments hold its number, or that make tasks for some team.</summary>
    private IQueryable<Rule> MayName(NamedThings things)
    {
        long[] ids = things.Ids.ToArray();
        string[] numbers = ids.Select(id => id.ToInvariantString()).ToArray();
        IQueryable<Rule> rules = db.Rules.Standing();
        return things.Thing switch
        {
            RuleThing.Section => rules.Where(rule => ids.Contains(rule.TriggerSectionId ?? 0) || rule.Actions.Any(action => ids.Contains(action.SectionId ?? 0)) || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Person => rules.Where(rule => ids.Contains(rule.TriggerPersonId ?? 0) || rule.Seats.Any(seat => ids.Contains(seat.PersonId))
                                                                                            || rule.Actions.Any(action => action.FollowerIds.Any(id => ids.Contains(id)) || numbers.Any(number => action.Comment!.Contains(number)))
                                                                                            || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Team => rules.Where(rule => ids.Contains(rule.TriggerTeamId ?? 0)
                                                  || rule.Actions.Any(action => ids.Contains(action.TeamId ?? 0) || action.NewTasks != null || numbers.Any(number => action.Comment!.Contains(number)))
                                                  || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Field => rules.Where(rule => ids.Contains(rule.TriggerFieldId ?? 0) || rule.Actions.Any(action => ids.Contains(action.FieldId ?? 0)) || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Option => rules.Where(rule => ids.Contains(rule.TriggerOptionId ?? 0) || rule.Actions.Any(action => ids.Contains(action.OptionId ?? 0)) || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Tag => rules.Where(rule => ids.Contains(rule.TriggerTagId ?? 0) || rule.Actions.Any(action => ids.Contains(action.TagId ?? 0)) || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Project => rules.Where(rule => rule.Actions.Any(action => ids.Contains(action.ProjectId ?? 0)) || numbers.Any(number => rule.ConditionsText!.Contains(number))),
            RuleThing.Task => rules.Where(rule => numbers.Any(number => rule.ConditionsText!.Contains(number))),
            _ => throw new InvalidOperationException($"No rule thing {things.Thing}."),
        };
    }
}
