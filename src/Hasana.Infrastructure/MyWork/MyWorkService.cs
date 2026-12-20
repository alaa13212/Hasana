using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Projects;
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
    IStatusOwings owings,
    TimeProvider clock) : IMyWorkService
{
    private static readonly TimeSpan COMPLETED_SPAN = TimeSpan.FromDays(7);

    public async Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<OwedAnswer> owedQuery = await owedAnswers.QueryAsync(scope.PersonId, cancellationToken);
        Board board = await ReadBoardAsync(scope, owedQuery, cancellationToken);
        DateTimeOffset since = clock.GetUtcNow() - COMPLETED_SPAN;
        Expression<Func<TaskItem, bool>>? passes = await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken);
        IQueryable<TaskItem> passing = db.Tasks.Where(scope.Tasks);
        if (passes is not null)
            passing = passing.Where(passes);

        List<long> completed = await passing.Where(task => task.AssigneeId == scope.PersonId && task.ClosedAt >= since)
            .OrderByDescending(task => task.ClosedAt).ThenByDescending(task => task.Id)
            .Select(task => task.Id)
            .ToListAsync(cancellationToken);
        IQueryable<TaskItem> shown = passing
            .Where(task => (task.AssigneeId == scope.PersonId && (task.ClosedAt == null || task.ClosedAt >= since))
                           || (task.ClosedAt == null && owedQuery.Any(answer => answer.TaskId == task.Id)));
        HashSet<long> eligible = (await shown.Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] pageIds = board.YourMove.Concat(board.Waiting).Concat(completed).Where(eligible.Contains)
            .Skip(Math.Max(query.Offset, 0)).Take(query.Count ?? int.MaxValue).ToArray();
        IQueryable<TaskItem> onPage = shown.Where(task => pageIds.Contains(task.Id));
        Dictionary<long, TaskRow> read = (await rows.ReadRowsAsync(onPage, calendar.Today, cancellationToken)).ToDictionary(row => row.Id);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, onPage, cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        List<MyTaskSection> sections = await db.MyTaskSections.AsNoTracking().Where(section => section.PersonId == scope.PersonId)
            .OrderBy(section => section.Position).ToListAsync(cancellationToken);
        HashSet<long> sectionIds = sections.Select(section => section.Id).ToHashSet();
        return new MyTasks(
            RowsOf(board.YourMove.Where(taskId => board.SectionOf.GetValueOrDefault(taskId) is not { } sectionId || !sectionIds.Contains(sectionId))),
            RowsOf(board.Waiting),
            RowsOf(completed),
            sections.Select(section => new MyTaskSectionView(section.Id, section.Name,
                RowsOf(board.YourMove.Where(taskId => board.SectionOf.GetValueOrDefault(taskId) == section.Id)))).ToList());

        List<MyTaskRow> RowsOf(IEnumerable<long> taskIds) => taskIds.Where(read.ContainsKey).Select(taskId =>
        {
            OwedAnswer? owed = board.Owed.GetValueOrDefault(taskId);
            return MyTaskRow.From(read[taskId], scope.PersonId) with
            {
                ProjectId = pages.GetValueOrDefault(taskId),
                IsBack = board.Back.Contains(taskId),
                Owed = owed?.Kind,
                AnswerDue = owed?.DueDate,
            };
        }).ToList();
    }

    public Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            Board board = await ReadBoardAsync(scope, await owedAnswers.QueryAsync(personId, cancellationToken), cancellationToken);
            List<long> order = board.YourMove.ToList();
            if (!order.Remove(form.TaskId))
                throw new RefusedException(Refusal.UnknownTask);
            if (form.SectionId is { } sectionId && !await db.MyTaskSections.AnyAsync(section => section.Id == sectionId && section.PersonId == personId, cancellationToken))
                throw new RefusedException(Refusal.UnknownSection);

            int before = form.BeforeTaskId is { } beforeId ? order.IndexOf(beforeId) : board.EndOf(order, form.SectionId);
            order.Insert(before < 0 ? order.Count : before, form.TaskId);
            await places.ArrangeAsync(new Arrangement(personId, order, board.Back.Where(taskId => taskId != form.TaskId).ToHashSet()), cancellationToken);
            MyTaskPlace moved = await db.MyTaskPlaces.SingleAsync(place => place.PersonId == personId && place.TaskId == form.TaskId, cancellationToken);
            moved.SectionId = form.SectionId;
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<long> AddSectionAsync(NewMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = session.RequirePersonId();
        MyTaskSection? added = null;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            int place = await db.MyTaskSections.Where(section => section.PersonId == personId).NextPlaceAsync(cancellationToken);
            added = new MyTaskSection { PersonId = personId, Name = form.Name.Trim(), Position = place };
            db.MyTaskSections.Add(added);
            await db.SaveChangesAsync(cancellationToken);
        });
        return added!.Id;
    }

    public Task RenameSectionAsync(RenameMyTaskSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            MyTaskSection section = await OwnSectionAsync(personId, form.SectionId, cancellationToken);
            section.Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task RemoveSectionAsync(long sectionId, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            MyTaskSection section = await OwnSectionAsync(personId, sectionId, cancellationToken);
            foreach (MyTaskPlace place in await db.MyTaskPlaces.Where(place => place.SectionId == sectionId).ToListAsync(cancellationToken))
                place.SectionId = null;

            db.MyTaskSections.Remove(section);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<TodayView> GetTodayAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        List<TaskItem> due = await AssignedOpen(scope).AsNoTracking()
            .Where(task => task.DueDate <= today && !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id))
            .OrderBy(task => task.DueDate).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        return new TodayView(due.Select(task => TodayTask.From(task, today)).ToList(), await ReadDueAnswersAsync(scope, today, cancellationToken),
            await ReadLateIntakeAsync(scope, calendar, cancellationToken), await ReadOwedStatusUpdatesAsync(scope, calendar, cancellationToken));
    }

    private IQueryable<TaskItem> Assigned(ReadScope scope) => db.Tasks.Where(scope.Tasks).Where(task => task.AssigneeId == scope.PersonId);

    private IQueryable<TaskItem> AssignedOpen(ReadScope scope) => Assigned(scope).Where(task => task.ClosedAt == null);

    private async Task<List<TodayAnswer>> ReadDueAnswersAsync(ReadScope scope, DateOnly today, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer> due = (await owedAnswers.QueryAsync(scope.PersonId, cancellationToken))
            .Where(answer => answer.DueDate <= today)
            .GroupBy(answer => new { answer.TaskId, answer.Kind })
            .Select(group => new OwedAnswer { TaskId = group.Key.TaskId, Kind = group.Key.Kind, DueDate = group.Min(answer => answer.DueDate), AskedAt = group.Max(answer => answer.AskedAt) });
        List<DueOnTask> read = await (
                from answer in due
                join task in db.Tasks.Where(scope.Tasks) on answer.TaskId equals task.Id
                orderby answer.DueDate, task.Id, answer.Kind
                select new DueOnTask(task, answer.Kind, answer.DueDate))
            .ToListAsync(cancellationToken);
        return read.Select(item => TodayAnswer.From(item.Task, new OwedDate(item.Kind, item.DueDate, item.DueDate < today))).ToList();
    }

    /// <summary>The Status updates the caller owes, as Project owner or, for a project with none, as a lead or Dispatcher of its owning team.</summary>
    private async Task<List<TodayStatusUpdate>> ReadOwedStatusUpdatesAsync(ReadScope scope, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        IQueryable<long> led = LedSeats(scope).Select(membership => membership.TeamId);
        IQueryable<Project> owed = db.Projects.AsNoTracking().Where(scope.Projects)
            .Where(project => project.OwnerId == scope.PersonId || (project.OwnerId == null && led.Contains(project.TeamId)));
        IReadOnlyList<ProjectOwing> owing = await owings.ReadAsync(owed, calendar, cancellationToken);
        return owing.OrderBy(item => item.Owing.DueDate).ThenBy(item => item.Project.Id)
            .Select(item => new TodayStatusUpdate(item.Project.Id, item.Project.Name, item.Owing.DueDate, item.Owing.IsLate))
            .ToList();
    }

    private async Task<List<TodayIntakeItem>> ReadLateIntakeAsync(ReadScope scope, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        List<Team> teams = await LedSeats(scope).AsNoTracking()
            .Select(membership => membership.Team)
            .ToListAsync(cancellationToken);
        List<LateItem> late = [];
        foreach (Team team in teams)
        {
            DateTimeOffset before = calendar.WaitedLongerThan(team.TriageTargetWorkingDays);
            List<TaskItem> waiting = await db.Tasks.AsNoTracking().Where(scope.Tasks)
                .Where(task => task.AssigneeId == null && task.ClosedAt == null && task.AssigneeTeamId == team.Id && task.IntakeEnteredAt < before)
                .ToListAsync(cancellationToken);
            late.AddRange(waiting.Select(task => new LateItem(task, team)));
        }

        return late.OrderBy(item => item.Task.IntakeEnteredAt).ThenBy(item => item.Task.Id)
            .Select(item => TodayIntakeItem.From(item.Task, item.Team))
            .ToList();
    }

    /// <summary>The caller's seats as a lead or Dispatcher.</summary>
    private IQueryable<TeamMembership> LedSeats(ReadScope scope) =>
        db.TeamMemberships.Where(membership => membership.PersonId == scope.PersonId && TeamRoutingExtensions.ADDRESSED_ROLES.Contains(membership.Role));

    /// <summary>The caller's open tasks by who must act, in the order they keep them.</summary>
    private async Task<Board> ReadBoardAsync(ReadScope scope, IQueryable<OwedAnswer> owedQuery, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> mine = AssignedOpen(scope);
        IQueryable<TaskItem> open = db.Tasks.Where(scope.Tasks)
            .Where(task => task.ClosedAt == null && (task.AssigneeId == scope.PersonId || owedQuery.Any(answer => answer.TaskId == task.Id)));
        Dictionary<long, DateTimeOffset> arrived = await mine.ToDictionaryAsync(task => task.Id, task => task.AssignedAt ?? task.CreatedAt, cancellationToken);
        HashSet<long> waiting = (await mine.Where(TaskWaits.IS_WAITING_ON_OTHERS).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<OwedAnswer> answers = await owedQuery.Where(answer => db.Tasks.Where(scope.Tasks).Any(task => task.Id == answer.TaskId)).ToListAsync(cancellationToken);
        Dictionary<long, OwedAnswer> owed = answers.GroupBy(answer => answer.TaskId)
            .ToDictionary(group => group.Key, group => group.MinBy(answer => answer.DueDate)!);
        foreach ((long taskId, OwedAnswer answer) in owed)
        {
            if (!arrived.TryGetValue(taskId, out DateTimeOffset at) || answer.AskedAt > at)
                arrived[taskId] = answer.AskedAt;
        }

        Dictionary<long, MyTaskPlace> kept = await db.MyTaskPlaces.AsNoTracking()
            .Where(place => place.PersonId == scope.PersonId && open.Any(task => task.Id == place.TaskId))
            .ToDictionaryAsync(place => place.TaskId, cancellationToken);
        List<long> ordered = arrived.Keys.OrderBy(RankOf).ThenByDescending(taskId => taskId).ToList();
        return new Board(
            ordered.Where(taskId => owed.ContainsKey(taskId) || !waiting.Contains(taskId)).ToList(),
            ordered.Where(taskId => !owed.ContainsKey(taskId) && waiting.Contains(taskId)).ToList(),
            owed,
            ordered.Where(taskId => kept.TryGetValue(taskId, out MyTaskPlace? place) && place.IsBack && place.Rank <= MyTaskPlace.RankOf(arrived[taskId])).ToHashSet(),
            kept.ToDictionary(pair => pair.Key, pair => pair.Value.SectionId));

        long RankOf(long taskId) => Math.Min(kept.TryGetValue(taskId, out MyTaskPlace? place) ? place.Rank : long.MaxValue, MyTaskPlace.RankOf(arrived[taskId]));
    }

    private async Task<MyTaskSection> OwnSectionAsync(long personId, long sectionId, CancellationToken cancellationToken) =>
        await db.MyTaskSections.SingleOrDefaultAsync(section => section.Id == sectionId && section.PersonId == personId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownSection);

    private sealed record Board(List<long> YourMove, List<long> Waiting, Dictionary<long, OwedAnswer> Owed, HashSet<long> Back, Dictionary<long, long?> SectionOf)
    {
        /// <summary>Where in <paramref name="order" />, the whole of Your move, a task goes to stand last in <paramref name="sectionId" />'s group; -1 for the end.</summary>
        public int EndOf(List<long> order, long? sectionId)
        {
            int last = order.FindLastIndex(taskId => SectionOf.GetValueOrDefault(taskId) == sectionId);
            return last < 0 ? -1 : last + 1;
        }
    }

    private sealed record DueOnTask(TaskItem Task, OwedKind Kind, DateOnly DueDate);

    private sealed record LateItem(TaskItem Task, Team Team);
}
