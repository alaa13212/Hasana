using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyWorkService(
    HasanaDbContext db,
    IVisibility visibility,
    ITaskRows rows,
    IOwedAnswers owedAnswers,
    IWorkingCalendarService calendars,
    IMyTaskPlaces places,
    ICurrentSession session,
    ITaskFiltering filtering,
    TimeProvider clock) : IMyWorkService
{
    private static readonly TimeSpan COMPLETED_SPAN = TimeSpan.FromDays(7);
    private static readonly TeamRole[] TRIAGING_ROLES = [TeamRole.Lead, TeamRole.Dispatcher];

    public async Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Board board = await ReadBoardAsync(scope, cancellationToken);
        DateTimeOffset since = clock.GetUtcNow() - COMPLETED_SPAN;
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken);
        IQueryable<TaskItem> passing = db.Tasks.Where(scope.Tasks);
        if (passes is not null)
            passing = passing.Where(passes);

        long[] completed = await passing
            .Where(task => task.AssigneeId == scope.PersonId && task.ClosedAt >= since)
            .OrderByDescending(task => task.ClosedAt).ThenByDescending(task => task.Id)
            .Select(task => task.Id)
            .ToArrayAsync(cancellationToken);
        long[] shown = board.YourMove.Concat(board.Waiting).Concat(completed).ToArray();
        Dictionary<long, TaskRow> read = (await rows.ReadRowsAsync(passing.Where(task => shown.Contains(task.Id)), calendar.Today, cancellationToken))
            .ToDictionary(row => row.Id);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, shown, cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        return new MyTasks(RowsOf(board.YourMove), RowsOf(board.Waiting), RowsOf(completed));

        List<MyTaskRow> RowsOf(IEnumerable<long> taskIds) => taskIds.Where(read.ContainsKey).Select(taskId =>
        {
            TaskRow row = read[taskId];
            OwedAnswer? owed = board.Owed.TryGetValue(taskId, out OwedAnswer answer) ? answer : null;
            return new MyTaskRow(row, pages.GetValueOrDefault(taskId), row.Assignee?.Id == scope.PersonId, board.Back.Contains(taskId), owed?.Kind, owed?.DueDate);
        }).ToList();
    }

    public Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            Board board = await ReadBoardAsync(await visibility.GetScopeAsync(cancellationToken), cancellationToken);
            List<long> order = board.YourMove.ToList();
            if (!order.Remove(form.TaskId))
                throw new RefusedException(Refusal.UnknownTask);

            int before = form.BeforeTaskId is { } beforeId ? order.IndexOf(beforeId) : -1;
            order.Insert(before < 0 ? order.Count : before, form.TaskId);
            await places.ArrangeAsync(new Arrangement(personId, order, board.Back.Where(taskId => taskId != form.TaskId).ToHashSet()), cancellationToken);
        });
    }

    public async Task<TodayView> GetTodayAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        List<TodayTask> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks)
            .Where(task => task.AssigneeId == scope.PersonId && task.ClosedAt == null && task.DueDate <= today
                           && !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
            .OrderBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => new TodayTask(task.Id, task.Name, task.DueDate!.Value, task.DueDate < today))
            .ToListAsync(cancellationToken);
        return new TodayView(tasks, await ReadDueAnswersAsync(scope, today, cancellationToken), await ReadLateIntakeAsync(scope, calendar, cancellationToken));
    }

    private async Task<List<TodayAnswer>> ReadDueAnswersAsync(ReadScope scope, DateOnly today, CancellationToken cancellationToken)
    {
        List<OwedAnswer> due = (await owedAnswers.ReadAsync([scope.PersonId], cancellationToken))
            .Where(answer => answer.DueDate <= today)
            .OrderBy(answer => answer.DueDate).ThenBy(answer => answer.TaskId)
            .ToList();
        long[] taskIds = due.Select(answer => answer.TaskId).ToArray();
        Dictionary<long, string> names = await db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id))
            .ToDictionaryAsync(task => task.Id, task => task.Name, cancellationToken);
        return due.Where(answer => names.ContainsKey(answer.TaskId))
            .Select(answer => new TodayAnswer(answer.TaskId, names[answer.TaskId], answer.Kind, answer.DueDate, answer.DueDate < today))
            .ToList();
    }

    private async Task<List<TodayIntakeItem>> ReadLateIntakeAsync(ReadScope scope, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        Dictionary<long, Team> teams = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == scope.PersonId && TRIAGING_ROLES.Contains(membership.Role))
            .Select(membership => membership.Team)
            .ToDictionaryAsync(team => team.Id, cancellationToken);
        long[] teamIds = teams.Keys.ToArray();
        List<TaskItem> waiting = await db.Tasks.AsNoTracking().Where(scope.Tasks)
            .Where(task => task.AssigneeId == null && task.ClosedAt == null && task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value))
            .OrderBy(task => task.IntakeEnteredAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        return waiting.Where(task => task.IsPastTriageTarget(calendar, teams[task.AssigneeTeamId!.Value].TriageTargetWorkingDays))
            .Select(task => new TodayIntakeItem(task.Id, task.Name, task.AssigneeTeamId!.Value, teams[task.AssigneeTeamId.Value].Name))
            .ToList();
    }

    /// <summary>The caller's open tasks by who must act, in the order they keep them.</summary>
    private async Task<Board> ReadBoardAsync(ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> mine = db.Tasks.Where(scope.Tasks).Where(task => task.AssigneeId == scope.PersonId && task.ClosedAt == null);
        Dictionary<long, DateTimeOffset> arrived = await mine.ToDictionaryAsync(task => task.Id, task => task.AssignedAt ?? task.CreatedAt, cancellationToken);
        HashSet<long> waiting = (await mine.Where(TaskWaits.IS_WAITING_ON_OTHERS).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<OwedAnswer> answers = (await owedAnswers.ReadAsync([scope.PersonId], cancellationToken)).ToList();
        long[] owedIds = answers.Select(answer => answer.TaskId).Distinct().ToArray();
        HashSet<long> readable = (await db.Tasks.Where(scope.Tasks).Where(task => owedIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        Dictionary<long, OwedAnswer> owed = answers.Where(answer => readable.Contains(answer.TaskId))
            .GroupBy(answer => answer.TaskId)
            .ToDictionary(group => group.Key, group => group.MinBy(answer => answer.DueDate));
        foreach ((long taskId, OwedAnswer answer) in owed)
        {
            if (!arrived.TryGetValue(taskId, out DateTimeOffset at) || answer.AskedAt > at)
                arrived[taskId] = answer.AskedAt;
        }

        Dictionary<long, MyTaskPlace> kept = await db.MyTaskPlaces.AsNoTracking().Where(place => place.PersonId == scope.PersonId)
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        List<long> ordered = arrived.Keys.OrderBy(RankOf).ThenByDescending(taskId => taskId).ToList();
        return new Board(
            ordered.Where(taskId => owed.ContainsKey(taskId) || !waiting.Contains(taskId)).ToList(),
            ordered.Where(taskId => !owed.ContainsKey(taskId) && waiting.Contains(taskId)).ToList(),
            owed,
            ordered.Where(taskId => kept.TryGetValue(taskId, out MyTaskPlace? place) && place.IsBack && place.Rank <= MyTaskPlace.RankOf(arrived[taskId])).ToHashSet());

        long RankOf(long taskId) => Math.Min(kept.TryGetValue(taskId, out MyTaskPlace? place) ? place.Rank : long.MaxValue, MyTaskPlace.RankOf(arrived[taskId]));
    }

    private sealed record Board(List<long> YourMove, List<long> Waiting, Dictionary<long, OwedAnswer> Owed, HashSet<long> Back);
}
