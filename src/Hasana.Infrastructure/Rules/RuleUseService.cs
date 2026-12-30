using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Forms;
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
    public async Task<RulesAndFormsInUse> FindRulesAndFormsUsingAsync(RuleUseQuery query, CancellationToken cancellationToken)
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
            RuleThing.Form => await OfFormAsync(query.Ids, cancellationToken),
            RuleThing.Task => await OfTasksAsync(query.Ids, scope, cancellationToken),
            RuleThing.Team => await OfTeamAsync(query.Ids, cancellationToken),
            _ => throw new RefusedException(Refusal.UnknownOption),
        };
        long? personId = session.IsAgent ? null : session.PersonId;
        IQueryable<Rule> known = found.Rules.Where(rule => rule.PersonId == null || rule.PersonId == personId);
        IQueryable<Project> readableProjects = db.Projects.Where(scope.Projects);
        IQueryable<Rule> readable = known.Where(rule => rule.ProjectId == null || readableProjects.Any(project => project.Id == rule.ProjectId));
        int readableCount = await readable.CountAsync(cancellationToken);
        int hiddenCount = await known.CountAsync(cancellationToken) - readableCount;
        List<Rule> named = await readable.OrderBy(rule => rule.Project != null ? rule.Project.Name : rule.Team != null ? rule.Team.Name : null).ThenBy(rule => rule.ProjectId).ThenBy(rule => rule.TeamId).ThenBy(rule => rule.Position).ThenBy(rule => rule.Id).Take(RulesAndFormsInUse.MAX_NAMED)
            .AsNoTracking().Include(rule => rule.Project).Include(rule => rule.Team).Include(rule => rule.Person).ToListAsync(cancellationToken);
        long[] namedIds = named.Select(rule => rule.Id).ToArray();
        List<long> stoppingIds = found.Stopping is { } stopping ? await stopping.Where(rule => namedIds.Contains(rule.Id)).Select(rule => rule.Id).ToListAsync(cancellationToken) : [];
        List<FilterChoice> forms = await FormsUsing(query).OrderBy(form => form.Id).Select(FilterChoice.FromItem<Form>()).ToListAsync(cancellationToken);
        return RulesAndFormsInUse.From(new RulesAndFormsInUseReadout(named.Select(rule => RuleInUse.From(rule, stoppingIds.Contains(rule.Id))).ToList(), readableCount, Math.Max(0, hiddenCount), forms));
    }

    /// <summary>The Forms of the project <paramref name="query" /> names that use one of the sections, Custom fields or Tags it asks about; none for any other thing.</summary>
    private IQueryable<Form> FormsUsing(RuleUseQuery query)
    {
        long?[] ids = query.Ids.Select(id => (long?)id).ToArray();
        IQueryable<Form> own = db.Forms.Where(form => form.ProjectId == query.ProjectId);
        return query.Thing switch
        {
            RuleThing.Section => own.Where(form => ids.Contains(form.SectionId) || form.Questions.Any(question => question.IsSectionPicker && question.Options.Any(option => ids.Contains(option.SectionId)))),
            RuleThing.Field => own.Where(form => form.Questions.Any(question => ids.Contains(question.CustomFieldId))),
            RuleThing.Tag => own.Where(form => form.Questions.Any(question => question.Options.Any(option => ids.Contains(option.TagId)))),
            _ => own.Where(_ => false),
        };
    }

    private RuleSearch Naming(NamedThings things) => new(db.Rules.Naming(things), db.Rules.NeedingToRun(things));

    private async Task<RuleSearch> OfSectionsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        long[] sectionIds = await db.Sections.Where(section => section.ProjectId == project.Id && query.Ids.Contains(section.Id)).Select(section => section.Id).ToArrayAsync(cancellationToken);
        return Naming(new NamedThings(RuleThing.Section, sectionIds));
    }

    /// <summary>The Rules of a project that name its own Custom fields or Tags, and those of Intakes and people that name one no other project offers them.</summary>
    private async Task<RuleSearch> OnListsAsync(RuleUseQuery query, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireWorkOnProjectAsync(query.ProjectId ?? 0, cancellationToken);
        RuleSearch anywhere = Naming(new NamedThings(query.Thing, query.Ids));
        RuleSearch elsewhere = query.Thing == RuleThing.Tag
            ? await OutsideProjectsOnTagsAsync(project.Id, query.Ids, cancellationToken)
            : OutsideProjectsOnFields(project.Id, query.Ids);
        return (anywhere with { Rules = anywhere.Rules.Where(rule => rule.ProjectId == project.Id) }).With(elsewhere);
    }

    /// <summary>The Rules of Intakes and people that name one of the Tags with <paramref name="tagIds" /> that no project but the one with <paramref name="projectId" /> lists.</summary>
    private async Task<RuleSearch> OutsideProjectsOnTagsAsync(long projectId, IReadOnlyList<long> tagIds, CancellationToken cancellationToken)
    {
        IQueryable<ProjectTag> others = db.ProjectTags.Where(listing => listing.ProjectId != projectId && db.Projects.Any(project => project.Id == listing.ProjectId));
        long[] lostIds = await db.Tags.Where(tag => tagIds.Contains(tag.Id) && !others.Any(listing => listing.TagId == tag.Id)).Select(tag => tag.Id).ToArrayAsync(cancellationToken);
        RuleSearch anywhere = Naming(new NamedThings(RuleThing.Tag, lostIds));
        return anywhere with { Rules = anywhere.Rules.Where(rule => rule.ProjectId == null) };
    }

    /// <summary>The Rules of Intakes and people that name one of the Custom fields with <paramref name="fieldIds" /> of a project, or ask for one by a name no other project has for one of its kind.</summary>
    private RuleSearch OutsideProjectsOnFields(long projectId, IReadOnlyList<long> fieldIds)
    {
        IQueryable<CustomField> going = db.CustomFields.Where(field => field.ProjectId == projectId && fieldIds.Contains(field.Id));
        IQueryable<CustomField> others = db.OfferedFields().Where(field => field.ProjectId != projectId || !fieldIds.Contains(field.Id));
        IQueryable<Rule> asking = db.Rules.AskingByName(going.Where(field => !others.Any(other => other.Kind == field.Kind && other.Name.ToLower() == field.Name.ToLower())));
        RuleSearch anywhere = Naming(new NamedThings(RuleThing.Field, fieldIds));
        return (anywhere with { Rules = anywhere.Rules.Where(rule => rule.ProjectId == null) }).With(new RuleSearch(asking, asking));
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
        return new RuleSearch(db.Rules.UsingTeams(teamIds), db.Rules.NeedingToRun(new NamedThings(RuleThing.Team, teamIds)));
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

    /// <summary>The Rules of other projects and of Intakes that name the one project with an id in <paramref name="projectIds" /> or a Form of it, and those of Intakes and people that use a Custom field or Tag only it offers.</summary>
    private async Task<RuleSearch> OfProjectAsync(IReadOnlyList<long> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count > 1)
            throw new RefusedException(Refusal.TooManySelected);

        Project project = await projects.RequireReadAsync(projectIds.SingleOrDefault(), cancellationToken);
        if (!await rights.MayDeleteOwnedByAsync(project.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectDeleteNotAllowed);

        long[] formIds = await db.Forms.Where(form => form.ProjectId == project.Id).Select(form => form.Id).ToArrayAsync(cancellationToken);
        RuleSearch anywhere = Naming(new NamedThings(RuleThing.Project, projectIds)).With(Naming(new NamedThings(RuleThing.Form, formIds)));
        long[] fieldIds = await db.CustomFields.Where(field => field.ProjectId == project.Id && !field.IsOffList).Select(field => field.Id).ToArrayAsync(cancellationToken);
        long[] tagIds = await db.ProjectTags.Where(listing => listing.ProjectId == project.Id).Select(listing => listing.TagId).ToArrayAsync(cancellationToken);
        return (anywhere with { Rules = anywhere.Rules.Where(rule => rule.ProjectId != project.Id) })
            .With(OutsideProjectsOnFields(project.Id, fieldIds))
            .With(await OutsideProjectsOnTagsAsync(project.Id, tagIds, cancellationToken));
    }

    /// <summary>The Rules that name the one Form with an id in <paramref name="formIds" />.</summary>
    private async Task<RuleSearch> OfFormAsync(IReadOnlyList<long> formIds, CancellationToken cancellationToken)
    {
        if (formIds.Count > 1)
            throw new RefusedException(Refusal.TooManySelected);

        long projectId = await db.Forms.Where(form => formIds.Contains(form.Id)).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownForm);
        Task<Project> read = projects.RequireReadAsync(projectId, cancellationToken);
        await read.RefuseUnknownProjectAsAsync(Refusal.UnknownForm);
        if (session.IsAgent || !await projects.CanDispatchAsync((await read).TeamId, cancellationToken))
            throw new RefusedException(Refusal.FormChangeNotAllowed);

        return Naming(new NamedThings(RuleThing.Form, formIds));
    }

    /// <summary>The Rules that name one of the tasks with <paramref name="taskIds" /> in <paramref name="scope" />, or a subtask of one.</summary>
    private async Task<RuleSearch> OfTasksAsync(IReadOnlyList<long> taskIds, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<long> readable = db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id)).Select(task => task.Id);
        IQueryable<long> withSubtasks = readable.Union(db.TaskAncestors.Where(above => readable.Contains(above.AncestorId)).Select(above => above.TaskId));
        long[] goneIds = await db.Tasks.Where(task => withSubtasks.Contains(task.Id)).Select(task => task.Id).ToArrayAsync(cancellationToken);
        return Naming(new NamedThings(RuleThing.Task, goneIds));
    }

    /// <summary>The Rules that use some things, and those that stop without them; null when none of them does.</summary>
    private sealed record RuleSearch(IQueryable<Rule> Rules, IQueryable<Rule>? Stopping)
    {
        /// <summary>The Rules of this and of <paramref name="other" />, which both know those that stop.</summary>
        public RuleSearch With(RuleSearch other) => new(Rules.Union(other.Rules), Stopping!.Union(other.Stopping!));
    }
}
