using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPageService(
    HasanaDbContext db,
    IVisibility visibility,
    ITaskRows rows,
    IReaderMoves moves,
    ITaskAccess access,
    ITaskFiltering filtering,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IPersonPageService
{
    public async Task<PersonDetail> GetPageAsync(PersonPageQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Person person = await db.People.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == query.PersonId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownPerson);
        List<PersonTeam> teams = await db.TeamMemberships.Where(membership => membership.PersonId == person.Id)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .Select(PersonTeam.FROM_MEMBERSHIP)
            .ToListAsync(cancellationToken);

        DateTimeOffset since = clock.GetUtcNow() - MyTaskPlace.COMPLETED_SPAN;
        IQueryable<TaskItem> shown = db.Tasks.Where(scope.Tasks).Where(task => task.AssigneeId == person.Id && (task.ClosedAt == null || task.ClosedAt >= since));
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken);
        if (passes is not null)
            shown = shown.Where(passes);

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Dictionary<long, PersonTaskRow> read = await ReadRowsAsync(shown, calendar.Today, cancellationToken);
        List<PersonTaskRow> open = await InOrderAsync(shown.Where(task => task.ClosedAt == null).OrderByDescending(task => task.AssignedAt ?? task.CreatedAt));
        List<PersonTaskRow> closed = await InOrderAsync(shown.Where(task => task.ClosedAt != null).OrderByDescending(task => task.ClosedAt));
        return PersonDetail.From(person, new PersonDetailReadout(teams, PersonTaskGroup.ListOf(open, WorkingCalendar.EndOfWeek(calendar.StartOfWeek(calendar.Today))), closed));

        async Task<List<PersonTaskRow>> InOrderAsync(IOrderedQueryable<TaskItem> tasks) =>
            (await tasks.ThenByDescending(task => task.Id).Select(task => task.Id).ToListAsync(cancellationToken)).Where(read.ContainsKey).Select(taskId => read[taskId]).ToList();
    }

    public async Task<IReadOnlyList<MemberWork>> GetTeamWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<TeamMembership> members = db.TeamMemberships.OfActivePeople().Where(membership => membership.TeamId == teamId);
        return await db.Tasks.Where(scope.Tasks)
            .Where(task => task.ClosedAt == null && members.Any(membership => membership.PersonId == task.AssigneeId))
            .SelectTested(db.IsLateOn(calendar.Today), (task, isLate) => new { PersonId = task.AssigneeId!.Value, IsLate = isLate })
            .GroupBy(task => task.PersonId)
            .Select(person => new MemberWork(person.Key, person.Count(), person.Count(task => task.IsLate)))
            .ToListAsync(cancellationToken);
    }

    /// <summary>The rows of <paramref name="tasks" /> by task, which the caller may read, on the working day <paramref name="today" />.</summary>
    private async Task<Dictionary<long, PersonTaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskRow> read = await rows.ReadRowsAsync(tasks, today, cancellationToken);
        IReadOnlySet<long> movedIds = await moves.FindAsync(read, cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, tasks, cancellationToken)).ToDictionary(page => page.Id);
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(tasks, cancellationToken);
        Dictionary<long, int> subtasks = await db.Tasks.Where(scope.Tasks).Where(subtask => tasks.Any(task => task.Id == subtask.ParentId)).GroupBy(subtask => subtask.ParentId!.Value)
            .Select(siblings => new { ParentId = siblings.Key, Count = siblings.Count() }).ToDictionaryAsync(siblings => siblings.ParentId, siblings => siblings.Count, cancellationToken);
        return read.ToDictionary(row => row.Id, row =>
        {
            TaskPage? page = pages.GetValueOrDefault(row.Id);
            return PersonTaskRow.From(row.MarkedAmong(movedIds), new PersonTaskReadout(page?.PageProjectId, page?.PageProjectName, changeable.Contains(row.Id), subtasks.GetValueOrDefault(row.Id)));
        });
    }
}
