using Hasana.Application.Calendar;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Organisations;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class DailyRoutineService(
    HasanaDbContext db,
    IVisibility visibility,
    IInboxService inbox,
    IOwedAnswers owedAnswers,
    IWorkingCalendarService calendars,
    ICurrentSession session,
    TimeProvider clock) : IDailyRoutineService
{
    public async Task<DailyRoutineView> GetAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        Reading reading = await ReadAsync(personId, cancellationToken);
        if (reading.IsDecided)
            return reading.ToView();

        bool isJustFinished = false;
        await ChangeHoldingAsync(personId, async () =>
        {
            reading = await ReadAsync(personId, cancellationToken);
            isJustFinished = !reading.IsDecided && reading.Decided == DailyRoutineOutcome.Finished;
            if (!reading.IsDecided)
                await KeepAsync(personId, (reading.Today, reading.Decided!.Value), cancellationToken);
        }, cancellationToken);
        return isJustFinished ? DailyRoutineView.Finished(isJustNow: true) : reading.ToView();
    }

    public Task SkipTodayAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return ChangeHoldingAsync(personId, async () =>
        {
            Reading reading = await ReadAsync(personId, cancellationToken);
            if (reading.Decided == DailyRoutineOutcome.Open)
                await KeepAsync(personId, (reading.Today, DailyRoutineOutcome.Skipped), cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Runs <paramref name="change" /> while neither the organisation settings nor what is kept for the person with <paramref name="personId" /> change.</summary>
    private Task ChangeHoldingAsync(long personId, Func<Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM organisations FOR SHARE", async () =>
        {
            await db.HoldPersonAsync(personId, cancellationToken);
            await change();
        });

    /// <summary>Has the person's kept day tell of <paramref name="day" />.</summary>
    private async Task KeepAsync(long personId, (DateOnly Date, DailyRoutineOutcome Outcome) day, CancellationToken cancellationToken)
    {
        DailyRoutineDay? kept = await db.DailyRoutineDays.SingleOrDefaultAsync(item => item.PersonId == personId, cancellationToken);
        kept ??= db.DailyRoutineDays.Add(new DailyRoutineDay { PersonId = personId }).Entity;
        (kept.Day, kept.Outcome) = day;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Reading> ReadAsync(long personId, CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = calendar.Today;
        if (!organisation.IsDailyRoutineOn || !calendar.IsWorkingDay(today) || !await HasRoutineAsync(personId, organisation, cancellationToken))
            return new Reading(today);

        TimeSpan wait = TimeSpan.FromHours(organisation.ReminderHour) - calendar.TimeOfDay.ToTimeSpan();
        if (wait > TimeSpan.Zero)
            return new Reading(today) { BeginsIn = wait };

        DailyRoutineOutcome? kept = await db.DailyRoutineDays.Where(day => day.PersonId == personId && day.Day == today).Select(day => (DailyRoutineOutcome?)day.Outcome).SingleOrDefaultAsync(cancellationToken);
        if (kept is not (null or DailyRoutineOutcome.Open))
            return new Reading(today) { Kept = kept, Decided = kept };

        List<DailyRoutineStepView> steps = [];
        foreach (DailyRoutineStep step in organisation.DailyRoutineSteps)
            steps.Add(DailyRoutineStepView.Of(step, await CountLeftAsync(step, today, cancellationToken)));

        return new Reading(today) { Kept = kept, Decided = DailyRoutineDay.Decide(kept, steps.Exists(step => !step.IsDone)), Steps = steps };
    }

    /// <summary>Whether the person with <paramref name="personId" /> is among those <paramref name="organisation" /> has the routine for.</summary>
    private async Task<bool> HasRoutineAsync(long personId, Organisation organisation, CancellationToken cancellationToken) => organisation.DailyRoutineAudience == DailyRoutineAudience.Everyone
        ? !await db.OnlyGuests().AnyAsync(person => person.Id == personId, cancellationToken)
        : await db.TeamMemberships.OfTeamsInUse().AnyAsync(membership => membership.PersonId == personId && membership.Role != TeamRole.Guest && organisation.DailyRoutineTeamIds.Contains(membership.TeamId), cancellationToken);

    /// <summary>How many things are left for the caller in <paramref name="step" />; one while no work is planned from <paramref name="today" /> on.</summary>
    private async Task<int> CountLeftAsync(DailyRoutineStep step, DateOnly today, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> assigned = db.Tasks.Where(task => task.AssigneeId == scope.PersonId);
        return step switch
        {
            DailyRoutineStep.Inbox => (await inbox.GetQueuesAsync(cancellationToken)).Sum(queue => queue.NewCount),
            DailyRoutineStep.LateTasks => await assigned.CountAsync(db.IsLateOn(today), cancellationToken),
            DailyRoutineStep.Answers => await CountAnswersAsync(scope, cancellationToken),
            DailyRoutineStep.PlannedWork => await assigned.AnyAsync(task => task.ClosedAt == null && (task.DueDate >= today || db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id)), cancellationToken) ? 0 : 1,
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Nothing says when this step is done."),
        };
    }

    /// <summary>How many verdicts and decisions My Tasks shows the reader of <paramref name="scope" /> as owed.</summary>
    private async Task<int> CountAnswersAsync(ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer> owed = await owedAnswers.QueryAskedAsync(scope.PersonId, cancellationToken);
        return await owed.CountAsync(answer => (answer.Kind == OwedKind.Review || answer.Kind == OwedKind.Decision) && db.Tasks.Where(scope.Tasks).Any(task => task.Id == answer.TaskId), cancellationToken);
    }

    /// <summary>A person's routine as read on <paramref name="Today" />.</summary>
    private sealed record Reading(DateOnly Today)
    {
        /// <summary>How long it is until the routine begins; null when it is not to come today.</summary>
        public TimeSpan? BeginsIn { get; init; }

        /// <summary>How the day is kept; null when it is not.</summary>
        public DailyRoutineOutcome? Kept { get; init; }

        /// <summary>How the day stands by what is left; null when the person has no routine now.</summary>
        public DailyRoutineOutcome? Decided { get; init; }

        public IReadOnlyList<DailyRoutineStepView> Steps { get; init; } = [];

        /// <summary>Whether the day is kept as it stands.</summary>
        public bool IsDecided => Kept == Decided;

        public DailyRoutineView ToView() => Decided switch
        {
            DailyRoutineOutcome.Open => DailyRoutineView.Open(Steps),
            DailyRoutineOutcome.Finished => DailyRoutineView.Finished(isJustNow: false),
            _ when BeginsIn is { } wait => DailyRoutineView.Beginning(wait),
            _ => DailyRoutineView.NONE,
        };
    }
}
