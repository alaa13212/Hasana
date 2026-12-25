using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleUseService(HasanaDbContext db, IRuleUsers users, IProjectAccess projects, IDeletionRights rights, ICurrentPerson currentPerson, IVisibility visibility, ICurrentSession session) : IRuleUseService
{
    public async Task<RulesInUse> FindRulesUsingAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlyList<RuleUser> found = query.Thing switch
        {
            RuleThing.Section => await OfSectionsAsync(query, cancellationToken),
            RuleThing.Field or RuleThing.Tag => await OnListsAsync(query, cancellationToken),
            RuleThing.Person when query.TeamId is { } teamId => await OfLeavingAsync(teamId, query.Ids, cancellationToken),
            RuleThing.Person => await OfPeopleAsync(query.Ids, cancellationToken),
            RuleThing.Project => await OfProjectsAsync(query.Ids, cancellationToken),
            RuleThing.Task => await OfTasksAsync(query.Ids, scope, cancellationToken),
            RuleThing.Team => throw new RefusedException(Refusal.UnknownTeam),
            _ => throw new RefusedException(Refusal.UnknownOption),
        };
        long[] projectIds = found.Select(user => user.Rule.ProjectId).Distinct().ToArray();
        long[] readableIds = await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToArrayAsync(cancellationToken);
        List<RuleInUse> readable = found.Where(user => readableIds.Contains(user.Rule.ProjectId))
            .Select(user => RuleInUse.From(user.Rule, user.Uses.Any(use => use.Part.Step != RuleStepKind.Action))).ToList();
        return RulesInUse.From(readable, found.Count - readable.Count);
    }

    private async Task<IReadOnlyList<RuleUser>> OfSectionsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        long[] sectionIds = await db.Sections.Where(section => section.ProjectId == project.Id && query.Ids.Contains(section.Id)).Select(section => section.Id).ToArrayAsync(cancellationToken);
        return await users.FindAsync(new NamedThings(RuleThing.Section, sectionIds), cancellationToken);
    }

    /// <summary>The Rules of a project that name its own Custom fields or Tags.</summary>
    private async Task<IReadOnlyList<RuleUser>> OnListsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        return (await users.FindAsync(new NamedThings(query.Thing, query.Ids), cancellationToken)).Where(user => user.Rule.ProjectId == project.Id).ToList();
    }

    private async Task<IReadOnlyList<RuleUser>> OfPeopleAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await users.FindAsync(new NamedThings(RuleThing.Person, personIds), cancellationToken);
    }

    /// <summary>The Rules that assign someone where they no longer are once they leave the team with <paramref name="teamId" />.</summary>
    private async Task<IReadOnlyList<RuleUser>> OfLeavingAsync(long teamId, IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        if (!tree.RightsIn(teamId, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken)).Has(TeamRight.ManageMembers))
            throw new RefusedException(Refusal.MembershipChangeNotAllowed);

        ILookup<long, long> teamsOf = (await db.TeamMemberships.AsNoTracking().Where(membership => personIds.Contains(membership.PersonId) && membership.Role != TeamRole.Guest).ToListAsync(cancellationToken))
            .ToLookup(membership => membership.PersonId, membership => membership.TeamId);
        return (await users.FindAsync(new NamedThings(RuleThing.Person, personIds), cancellationToken))
            .Select(user => user with { Uses = user.Uses.Where(use => IsLost(use, user.Rule.Project.TeamId)).ToList() }).Where(user => user.Uses.Count > 0).ToList();

        bool IsLost(RuleUse use, long ownerId)
        {
            List<long> teamIds = teamsOf[use.Part.Id].ToList();
            return use.IsAssigned && use.IsSeatedIn(teamIds, ownerId) && !use.IsSeatedIn(teamIds.Where(id => id != teamId).ToList(), ownerId);
        }
    }

    /// <summary>The Rules of other projects that name one of those with <paramref name="projectIds" />.</summary>
    private async Task<IReadOnlyList<RuleUser>> OfProjectsAsync(IReadOnlyList<long> projectIds, CancellationToken cancellationToken)
    {
        foreach (long projectId in projectIds)
        {
            Project project = await projects.RequireReadAsync(projectId, cancellationToken);
            if (!await rights.MayDeleteOwnedByAsync(project.TeamId, cancellationToken))
                throw new RefusedException(Refusal.ProjectDeleteNotAllowed);
        }

        return (await users.FindAsync(new NamedThings(RuleThing.Project, projectIds), cancellationToken)).Where(user => !projectIds.Contains(user.Rule.ProjectId)).ToList();
    }

    /// <summary>The Rules that name one of the tasks with <paramref name="taskIds" /> in <paramref name="scope" />, or a subtask of one.</summary>
    private async Task<IReadOnlyList<RuleUser>> OfTasksAsync(IReadOnlyList<long> taskIds, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id);
        long[] goneIds = await db.Tasks.Where(task => readable.Contains(task.Id) || task.Ancestors.Any(above => readable.Contains(above.AncestorId))).Select(task => task.Id).ToArrayAsync(cancellationToken);
        return await users.FindAsync(new NamedThings(RuleThing.Task, goneIds), cancellationToken);
    }
}
