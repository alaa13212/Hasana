using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleUseService(HasanaDbContext db, IProjectAccess projects, IDeletionRights rights, ICurrentPerson currentPerson, IVisibility visibility, ICurrentSession session) : IRuleUseService
{
    public async Task<RulesInUse> FindRulesUsingAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        RuleSearch found = query.Thing switch
        {
            RuleThing.Section => await OfSectionsAsync(query, cancellationToken),
            RuleThing.Field or RuleThing.Tag => await OnListsAsync(query, cancellationToken),
            RuleThing.Person when query.TeamId is { } teamId => await OfLeavingAsync(teamId, query.Ids, cancellationToken),
            RuleThing.Person => await OfPeopleAsync(query.Ids, cancellationToken),
            RuleThing.Project => await OfProjectAsync(query.Ids, cancellationToken),
            RuleThing.Task => await OfTasksAsync(query.Ids, scope, cancellationToken),
            RuleThing.Team => await OfTeamAsync(query.Ids, cancellationToken),
            _ => throw new RefusedException(Refusal.UnknownOption),
        };
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<Rule> readable = found.Rules.Where(rule => rule.TeamId != null || readableProjects.Any(project => project.Id == rule.ProjectId));
        int readableCount = await readable.CountAsync(cancellationToken);
        int hiddenCount = await found.Rules.CountAsync(cancellationToken) - readableCount;
        List<Rule> named = await readable.OrderBy(rule => rule.Project!.Name ?? rule.Team!.Name).ThenBy(rule => rule.ProjectId).ThenBy(rule => rule.TeamId).ThenBy(rule => rule.Position).ThenBy(rule => rule.Id).Take(RulesInUse.MAX_NAMED)
            .AsNoTracking().AsSplitQuery().Include(rule => rule.Project).Include(rule => rule.Team).Include(rule => rule.Namings).ToListAsync(cancellationToken);
        return RulesInUse.From(named.Select(rule => RuleInUse.From(rule, found.HasToStop(rule))).ToList(), (readableCount, Math.Max(0, hiddenCount)));
    }

    private RuleSearch Naming(NamedThings things) => new(db.Rules.Naming(things), things);

    private async Task<RuleSearch> OfSectionsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        long[] sectionIds = await db.Sections.Where(section => section.ProjectId == project.Id && query.Ids.Contains(section.Id)).Select(section => section.Id).ToArrayAsync(cancellationToken);
        return Naming(new NamedThings(RuleThing.Section, sectionIds));
    }

    /// <summary>The Rules of a project that name its own Custom fields or Tags, and those of Intakes that name one no other project offers them.</summary>
    private async Task<RuleSearch> OnListsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        if (query.Thing == RuleThing.Tag)
        {
            long[] lostIds = await db.Tags.Where(tag => query.Ids.Contains(tag.Id) && !tag.Listings.Any(listing => listing.ProjectId != project.Id)).Select(tag => tag.Id).ToArrayAsync(cancellationToken);
            NamedThings all = new(RuleThing.Tag, query.Ids);
            IQueryable<Rule> ofIntakes = db.Rules.Naming(new NamedThings(RuleThing.Tag, lostIds)).Where(rule => rule.TeamId != null);
            return new RuleSearch(db.Rules.Naming(all).Where(rule => rule.ProjectId == project.Id || ofIntakes.Any(other => other.Id == rule.Id)), all);
        }

        RuleSearch anywhere = Naming(new NamedThings(RuleThing.Field, query.Ids));
        long[] byName = await KnowingByNameAsync(project.Id, query.Ids, cancellationToken);
        IQueryable<Rule> naming = anywhere.Rules.Where(rule => rule.ProjectId == project.Id || rule.TeamId != null);
        return anywhere with { Rules = db.Rules.Standing().Where(rule => naming.Any(other => other.Id == rule.Id) || byName.Contains(rule.Id)), StoppedIds = byName };
    }

    /// <summary>The ids of the Rules of Intakes with a condition on one of the Custom fields with <paramref name="fieldIds" /> of a project, by a name no other project has for one of its kind.</summary>
    private async Task<long[]> KnowingByNameAsync(long projectId, IReadOnlyList<long> fieldIds, CancellationToken cancellationToken)
    {
        IQueryable<CustomField> others = db.CustomFields.Where(field => !field.IsOffList && !(field.ProjectId == projectId && fieldIds.Contains(field.Id)));
        var lost = (await db.CustomFields.Where(field => field.ProjectId == projectId && fieldIds.Contains(field.Id)
                                                         && !others.Any(other => other.Kind == field.Kind && other.Name.ToLower() == field.Name.ToLower()))
            .Select(field => new { Name = (string?)field.Name.ToLower(), Kind = (CustomFieldKind?)field.Kind }).ToListAsync(cancellationToken)).ToHashSet();
        if (lost.Count == 0)
            return [];

        var rules = await db.Rules.Standing().Where(rule => rule.TeamId != null && rule.ConditionsText != null).Select(rule => new { rule.Id, rule.ConditionsText }).ToListAsync(cancellationToken);
        return rules.Where(rule => RuleFilter.Read(rule.ConditionsText)!.AllConditions()
            .Any(condition => condition.Field == FilterField.CustomField && lost.Contains(new { Name = condition.CustomName?.ToLowerInvariant(), Kind = condition.CustomKind }))).Select(rule => rule.Id).ToArray();
    }

    private async Task<RuleSearch> OfPeopleAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return Naming(new NamedThings(RuleThing.Person, personIds));
    }

    /// <summary>The Rules that name one of the teams with <paramref name="teamIds" /> or assign someone in it, but those of the Intakes that go with them.</summary>
    private async Task<RuleSearch> OfTeamAsync(IReadOnlyList<long> teamIds, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RuleSearch naming = Naming(new NamedThings(RuleThing.Team, teamIds));
        return naming with
        {
            Rules = db.Rules.Standing().Where(rule => (rule.TeamId == null || !teamIds.Contains(rule.TeamId.Value))
                                                      && (naming.Rules.Any(other => other.Id == rule.Id) || rule.Seats.Any(seat => seat.TeamId != null && teamIds.Contains(seat.TeamId.Value)))),
        };
    }

    /// <summary>The Rules that assign someone where they no longer are once they leave the team with <paramref name="teamId" />.</summary>
    private async Task<RuleSearch> OfLeavingAsync(long teamId, IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        if (!tree.RightsIn(teamId, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken)).Has(TeamRight.ManageMembers))
            throw new RefusedException(Refusal.MembershipChangeNotAllowed);

        IQueryable<TeamMembership> held = db.TeamMemberships.Where(membership => membership.Role != TeamRole.Guest);
        return new RuleSearch(db.Rules.Standing().Where(rule => rule.Seats.Any(seat => personIds.Contains(seat.PersonId)
                                                                                      && held.Any(membership => membership.TeamId == teamId && membership.PersonId == seat.PersonId
                                                                                                                && (seat.TeamId == null || seat.TeamId == teamId || (rule.TeamId ?? rule.Project!.TeamId) == teamId))
                                                                                      && !held.Any(membership => membership.TeamId != teamId && membership.PersonId == seat.PersonId
                                                                                                                 && (seat.TeamId == null || seat.TeamId == membership.TeamId || (rule.TeamId ?? rule.Project!.TeamId) == membership.TeamId)))), null);
    }

    /// <summary>The Rules of other projects that name the one project with an id in <paramref name="projectIds" />.</summary>
    private async Task<RuleSearch> OfProjectAsync(IReadOnlyList<long> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count > 1)
            throw new RefusedException(Refusal.TooManySelected);

        Project project = await projects.RequireReadAsync(projectIds.SingleOrDefault(), cancellationToken);
        if (!await rights.MayDeleteOwnedByAsync(project.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectDeleteNotAllowed);

        RuleSearch anywhere = Naming(new NamedThings(RuleThing.Project, projectIds));
        return anywhere with { Rules = anywhere.Rules.Where(rule => rule.ProjectId != project.Id) };
    }

    /// <summary>The Rules that name one of the tasks with <paramref name="taskIds" /> in <paramref name="scope" />, or a subtask of one.</summary>
    private async Task<RuleSearch> OfTasksAsync(IReadOnlyList<long> taskIds, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id);
        long[] goneIds = await db.Tasks.Where(task => readable.Contains(task.Id) || task.Ancestors.Any(above => readable.Contains(above.AncestorId))).Select(task => task.Id).ToArrayAsync(cancellationToken);
        return Naming(new NamedThings(RuleThing.Task, goneIds));
    }

    /// <summary>The Rules that use some things, and the things that stop a Rule whose trigger or conditions name them; null when none of them does.</summary>
    private sealed record RuleSearch(IQueryable<Rule> Rules, NamedThings? Stopping)
    {
        /// <summary>The ids of the Rules that stop without them whatever they name.</summary>
        public IReadOnlyCollection<long> StoppedIds { get; init; } = [];

        /// <summary>Whether <paramref name="rule" />, read with its namings, stops without the things.</summary>
        public bool HasToStop(Rule rule) => StoppedIds.Contains(rule.Id) || Stopping is { } things && rule.Namings.Any(naming => naming.IsNeededToRun && things.Include(naming));
    }
}
