using Hasana.Application.Sections;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectService(HasanaDbContext db, IProjectAccess access, IVisibility visibility, ICurrentSession session, TimeProvider clock) : IProjectService
{
    public async Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.AsNoTracking()
            .Where(scope.Projects)
            .OrderBy(project => project.Name)
            .ThenBy(project => project.Id)
            .Select(project => new ProjectSummary(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name,
                db.ProjectPins.Any(pin => pin.PersonId == scope.PersonId && pin.ProjectId == project.Id)))
            .ToListAsync(cancellationToken);
    }

    public async Task<long> CreateProjectAsync(NewProjectForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        await access.RequireWorkAsync(teamId, cancellationToken);
        List<long> memberIds = form.MemberIds.Distinct().ToList();
        if (await db.People.CountAsync(person => memberIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != memberIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        Project project = new() { Name = form.Name.Trim(), Kind = form.Kind, Visibility = form.Visibility, TeamId = teamId, CreatedAt = clock.GetUtcNow() };
        db.Projects.Add(project);
        db.ProjectMembers.AddRange(memberIds.Select(personId => new ProjectMember { Project = project, PersonId = personId }));
        await db.SaveChangesAsync(cancellationToken);
        return project.Id;
    }

    public async Task<ProjectDetail> GetProjectAsync(ProjectQuery query, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(query.ProjectId, cancellationToken);
        RefusalRules.Enforce(query);
        TaskFilter filter = query.Filter ?? project.DefaultFilter;
        bool isWindowed = filter is TaskFilter.OpenAndRecentlyClosed or TaskFilter.CompletedOnly;
        int windowDays = query.WindowDays ?? (isWindowed ? await ReadBacklogWindowDaysAsync(cancellationToken) : Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS);
        DateTimeOffset since = query.Since is { } day ? await StartOfDayAsync(day, cancellationToken) : clock.GetUtcNow().DaysBefore(windowDays);
        IQueryable<TaskHome> homes = db.TaskHomes.AsNoTracking().Where(home => home.ProjectId == project.Id);
        homes = filter switch
        {
            TaskFilter.Incomplete => homes.Where(home => home.Task.ClosedAt == null),
            TaskFilter.OpenAndRecentlyClosed => homes.Where(home => home.Task.ClosedAt == null || home.Task.ClosedAt >= since),
            TaskFilter.CompletedOnly => homes.Where(home => home.Task.ClosedAt != null && home.Task.ClosedAt >= since),
            _ => homes,
        };

        List<TaskRowEntry> rows = await homes
            .OrderBy(home => home.Position)
            .ThenBy(home => home.TaskId)
            .Select(home => new TaskRowEntry(home.SectionId, new TaskRow(home.TaskId, home.Task.Name, home.Task.Status, db.Tasks.Count(subtask => subtask.ParentId == home.TaskId),
                home.Task.Assignee == null ? null : new PersonSummary(home.Task.Assignee.Id, home.Task.Assignee.Name, home.Task.Assignee.Email), home.Task.Review != null,
                db.TasksToReassign.Any(left => left.Id == home.TaskId))))
            .ToListAsync(cancellationToken);
        List<Section> sections = await db.Sections.AsNoTracking()
            .Where(section => section.ProjectId == project.Id)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .ToListAsync(cancellationToken);
        List<SectionView> views =
        [
            new(null, null, TasksIn(rows, null)),
            .. sections.Select(section => new SectionView(section.Id, section.Name, TasksIn(rows, section.Id))),
        ];
        return new ProjectDetail(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name,
            await access.CanWorkAsync(project.TeamId, cancellationToken), filter, windowDays, query.Since, views,
            await db.ProjectPins.AnyAsync(pin => pin.PersonId == session.RequirePersonId() && pin.ProjectId == project.Id, cancellationToken));
    }

    public async Task<long> AddSectionAsync(NewSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        int last = await db.Sections.Where(section => section.ProjectId == form.ProjectId).MaxAsync(section => (int?)section.Position, cancellationToken) ?? 0;
        Section added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), Position = last + 1 };
        db.Sections.Add(added);
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.OwnerId, cancellationToken);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            (await ReadSectionsAsync(form.OwnerId, cancellationToken)).Require(form.SectionId).Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(form.OwnerId, cancellationToken);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            List<Section> sections = await ReadSectionsAsync(form.OwnerId, cancellationToken);
            sections.Move(sections.Require(form.SectionId), form.Places);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(form.OwnerId, cancellationToken);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            Section section = (await ReadSectionsAsync(form.OwnerId, cancellationToken)).Require(form.SectionId);
            List<TaskHome> homes = await db.TaskHomes.Where(home => home.ProjectId == form.OwnerId && (home.SectionId == section.Id || home.SectionId == null))
                .OrderBy(home => home.Position).ThenBy(home => home.TaskId).ToListAsync(cancellationToken);
            List<TaskHome> loose = homes.Where(home => home.SectionId is null).ToList();
            homes.Where(home => home.SectionId is not null).ToList().MoveToNoSection(loose);
            db.Sections.Remove(section);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyList<ProjectMemberSummary>> GetMembersAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        return await db.ProjectMembers.AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Person.Name)
            .ThenBy(member => member.PersonId)
            .Select(member => new ProjectMemberSummary(member.PersonId, member.Person.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task AddMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        long personId = form.PersonId!.Value;
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        if (await db.ProjectMembers.AnyAsync(member => member.ProjectId == form.ProjectId && member.PersonId == personId, cancellationToken))
            return;

        db.ProjectMembers.Add(new ProjectMember { ProjectId = form.ProjectId, PersonId = personId });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        long personId = form.PersonId!.Value;
        await db.ProjectMembers.Where(member => member.ProjectId == form.ProjectId && member.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task SetVisibilityAsync(ProjectVisibilityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        await db.Projects.Where(project => project.Id == form.ProjectId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(project => project.Visibility, form.Visibility), cancellationToken);
    }

    public async Task<ProjectReviewRules> GetReviewRulesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        List<Person> required = await db.ProjectRequiredReviewers.AsNoTracking()
            .Where(rule => rule.ProjectId == projectId)
            .OrderBy(rule => rule.Person.Name).ThenBy(rule => rule.PersonId)
            .Select(rule => rule.Person)
            .ToListAsync(cancellationToken);
        return new ProjectReviewRules(project.ShouldCompleteOnApproval, project.ShouldCountStaleApprovals, required.Select(PersonSummary.From).ToList(),
            await access.CanLeadAsync(project.TeamId, cancellationToken));
    }

    public async Task SetReviewRulesAsync(ReviewRulesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Project owned = await access.RequireReadAsync(form.ProjectId, cancellationToken);
        if (!await access.CanLeadAsync(owned.TeamId, cancellationToken))
            throw new RefusedException(Refusal.ReviewRulesNotAllowed);

        List<long> wanted = form.RequiredReviewerIds.Distinct().ToList();
        await db.ChangeHoldingProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.Include(item => item.RequiredReviewers).SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            List<long> added = wanted.Where(id => project.RequiredReviewers.All(rule => rule.PersonId != id)).ToList();
            if (await db.People.CountAsync(person => added.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != added.Count)
                throw new RefusedException(Refusal.UnknownPerson);

            project.ShouldCompleteOnApproval = form.ShouldCompleteOnApproval;
            project.ShouldCountStaleApprovals = form.ShouldCountStaleApprovals;
            project.RequiredReviewers.RemoveAll(rule => !wanted.Contains(rule.PersonId));
            project.RequiredReviewers.AddRange(added.Select(id => new ProjectRequiredReviewer { PersonId = id }));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task PinProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        await db.Database.ExecuteSqlAsync($"INSERT INTO project_pins (person_id, project_id) VALUES ({session.RequirePersonId()}, {projectId}) ON CONFLICT DO NOTHING", cancellationToken);
    }

    public async Task UnpinProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        await db.ProjectPins.Where(pin => pin.PersonId == callerId && pin.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
    }

    private static List<TaskRow> TasksIn(List<TaskRowEntry> rows, long? sectionId) =>
        rows.Where(row => row.SectionId == sectionId).Select(row => row.Row).ToList();

    /// <summary>A project's sections in order, tracked.</summary>
    private async Task<List<Section>> ReadSectionsAsync(long projectId, CancellationToken cancellationToken) =>
        await db.Sections.Where(section => section.ProjectId == projectId)
            .OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);

    private async Task<DateTimeOffset> StartOfDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        CalendarSettings settings = await db.Organisations.AsNoTracking()
            .Select(organisation => new CalendarSettings(organisation.WorkWeek, organisation.TimeZone))
            .SingleAsync(cancellationToken);
        return new WorkingCalendar(settings, clock).StartOf(day);
    }

    private async Task<int> ReadBacklogWindowDaysAsync(CancellationToken cancellationToken) =>
        await db.Organisations.Select(organisation => (int?)organisation.BacklogCompletionWindowDays).FirstOrDefaultAsync(cancellationToken)
        ?? Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>A task row and the id of the section it sits in.</summary>
    private sealed record TaskRowEntry(long? SectionId, TaskRow Row);
}
