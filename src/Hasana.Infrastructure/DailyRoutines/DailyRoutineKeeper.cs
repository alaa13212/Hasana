using Hasana.Application.DailyRoutines;
using Hasana.Application.MyWork;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class DailyRoutineKeeper(HasanaDbContext db, IVisibility visibility, IInboxItemReader inbox, IOwedAnswers owedAnswers, TimeProvider clock) : IDailyRoutineKeeper
{
    public async Task<DailyRoutineView> ReadAsync(long personId, CancellationToken cancellationToken)
    {
        Reading reading = await ReadStepsAsync(personId, cancellationToken);
        if (!reading.ShouldKeep)
            return reading.ToView();

        await ChangeHoldingAsync(personId, async () =>
        {
            reading = await ReadStepsAsync(personId, cancellationToken);
            if (reading.ShouldKeep)
                await KeepAsync(new DailyRoutineDay { PersonId = personId, Day = reading.Today, Outcome = reading.Outcome!.Value }, cancellationToken);
        }, cancellationToken);
        return reading.ToView();
    }

    public async Task FinishIfDoneAsync(long personId, CancellationToken cancellationToken)
    {
        if (await FindDoneDayAsync(personId, cancellationToken) is null)
            return;

        await ChangeHoldingAsync(personId, async () =>
        {
            if (await FindDoneDayAsync(personId, cancellationToken) is { } today)
                await KeepAsync(new DailyRoutineDay { PersonId = personId, Day = today, Outcome = DailyRoutineOutcome.Finished }, cancellationToken);
        }, cancellationToken);
    }

    public Task SkipTodayAsync(long personId, CancellationToken cancellationToken) => ChangeHoldingAsync(personId, async () =>
    {
        Reading reading = await ReadStepsAsync(personId, cancellationToken);
        if (reading.Outcome == DailyRoutineOutcome.Open)
            await KeepAsync(new DailyRoutineDay { PersonId = personId, Day = reading.Today, Outcome = DailyRoutineOutcome.Skipped }, cancellationToken);
    }, cancellationToken);

    public async Task NoteDoneSaidAsync(long personId, CancellationToken cancellationToken)
    {
        DateOnly today = (await ReadOrganisationAsync(cancellationToken)).CalendarBy(clock).Today;
        await db.DailyRoutineDays.Where(day => day.PersonId == personId && day.Day == today && day.Outcome == DailyRoutineOutcome.Finished)
            .ExecuteUpdateAsync(setters => setters.SetProperty(day => day.IsDoneSaid, true), cancellationToken);
    }

    public async Task<TodaysUpdateStep> ReadUpdateStepAsync(long personId, CancellationToken cancellationToken)
    {
        Organisation organisation = await ReadOrganisationAsync(cancellationToken);
        Reading reading = await ReadDayAsync(personId, organisation, cancellationToken);
        bool hasStep = organisation.DailyRoutineSteps.Contains(DailyRoutineStep.TodaysUpdate);
        return new TodaysUpdateStep(reading.Today, reading.IsOn && hasStep, reading.Outcome == DailyRoutineOutcome.Skipped, hasStep ? reading.BeginsIn : null);
    }

    public Task ChangeHoldingUpdateStepAsync(long personId, Func<TodaysUpdateStep, Task> change, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(personId, async () => await change(await ReadUpdateStepAsync(personId, cancellationToken)), cancellationToken);

    public Task RemindAsync(long personId, Action queue, CancellationToken cancellationToken) => ChangeHoldingAsync(personId, async () =>
    {
        Organisation organisation = await ReadOrganisationAsync(cancellationToken);
        if (!organisation.CanRemindOfDailyRoutine(personId, organisation.CalendarBy(clock)))
            return;

        Reading reading = await ReadStepsAsync(personId, organisation, cancellationToken);
        if (reading is not { Outcome: DailyRoutineOutcome.Open, Kept: null or { IsReminded: false } })
            return;

        queue();
        await KeepAsync(new DailyRoutineDay { PersonId = personId, Day = reading.Today, Outcome = DailyRoutineOutcome.Open, IsReminded = true }, cancellationToken);
    }, cancellationToken);

    public async Task<DailyRoutineLeft?> FindLeftAsync(long personId, DateTimeOffset queuedAt, CancellationToken cancellationToken)
    {
        Organisation organisation = await ReadOrganisationAsync(cancellationToken);
        WorkingCalendar calendar = organisation.CalendarBy(clock);
        if (organisation.DailyRoutineReminder == DailyRoutineReminder.None || calendar.DayOf(queuedAt) != calendar.Today)
            return null;

        Language? language = await db.People.Where(person => person.Id == personId && person.DeactivatedAt == null).Select(person => person.Language).SingleOrDefaultAsync(cancellationToken);
        Reading reading = await ReadStepsAsync(personId, organisation, cancellationToken);
        if (language is null || reading is not { Outcome: DailyRoutineOutcome.Open, Deadline: { } deadline } || deadline.Left <= TimeSpan.Zero)
            return null;

        IReadOnlyList<DailyRoutineStep> left = reading.Steps.Where(step => !step.IsDone).Select(step => step.Step).ToList();
        return new DailyRoutineLeft(left, await CountNewAsync(personId, cancellationToken), deadline.Time, calendar.Now + deadline.Left, language);
    }

    private Task<Organisation> ReadOrganisationAsync(CancellationToken cancellationToken) => db.Organisations.AsNoTracking().SingleAsync(cancellationToken);

    /// <summary>Runs <paramref name="change" /> while neither the organisation settings nor what is kept for the person with <paramref name="personId" /> change.</summary>
    private Task ChangeHoldingAsync(long personId, Func<Task> change, CancellationToken cancellationToken) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM organisations FOR SHARE", async () =>
        {
            await db.HoldPersonAsync(personId, cancellationToken);
            await change();
        });

    /// <summary>Keeps <paramref name="day" /> in place of the person's last one, reminded when that was the same day and was.</summary>
    private async Task KeepAsync(DailyRoutineDay day, CancellationToken cancellationToken)
    {
        if (await db.DailyRoutineDays.SingleOrDefaultAsync(item => item.PersonId == day.PersonId, cancellationToken) is { } last)
        {
            day.IsReminded |= last.IsReminded && last.Day == day.Day;
            db.Entry(last).CurrentValues.SetValues(day);
        }
        else
        {
            db.DailyRoutineDays.Add(day);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Today, when the person with <paramref name="personId" /> has the routine open of which no step is left; null otherwise.</summary>
    private async Task<DateOnly?> FindDoneDayAsync(long personId, CancellationToken cancellationToken)
    {
        Organisation organisation = await ReadOrganisationAsync(cancellationToken);
        Reading reading = await ReadDayAsync(personId, organisation, cancellationToken);
        if (reading.Kept is not { Outcome: DailyRoutineOutcome.Open })
            return null;

        foreach (DailyRoutineStep step in organisation.DailyRoutineSteps)
        {
            if (await CountLeftAsync(new StepOfDay(personId, step, reading.Today), cancellationToken) > 0)
                return null;
        }

        return reading.Today;
    }

    /// <summary>The routine of the person with <paramref name="personId" />, with what is left in each step while it is not over.</summary>
    private async Task<Reading> ReadStepsAsync(long personId, CancellationToken cancellationToken) => await ReadStepsAsync(personId, await ReadOrganisationAsync(cancellationToken), cancellationToken);

    /// <summary>As <see cref="ReadStepsAsync(long, CancellationToken)" />, by the settings of <paramref name="organisation" />.</summary>
    private async Task<Reading> ReadStepsAsync(long personId, Organisation organisation, CancellationToken cancellationToken)
    {
        Reading reading = await ReadDayAsync(personId, organisation, cancellationToken);
        if (!reading.IsOn || reading.Kept is { Outcome: not DailyRoutineOutcome.Open })
            return reading;

        List<DailyRoutineStepView> steps = [];
        foreach (DailyRoutineStep step in organisation.DailyRoutineSteps)
            steps.Add(DailyRoutineStepView.Of(step, await CountLeftAsync(new StepOfDay(personId, step, reading.Today), cancellationToken)));

        return reading with { Outcome = DailyRoutineDay.Decide(reading.Kept?.Outcome, steps.Exists(step => !step.IsDone)), Steps = steps };
    }

    /// <summary>Whether the person with <paramref name="personId" /> has the routine of <paramref name="organisation" /> now, and how their day is kept.</summary>
    private async Task<Reading> ReadDayAsync(long personId, Organisation organisation, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = organisation.CalendarBy(clock);
        DateOnly today = calendar.Today;
        if (!organisation.HasDailyRoutineOn(today, calendar) || !await HasRoutineAsync(personId, organisation, cancellationToken))
            return new Reading { Today = today };

        TimeSpan wait = TimeSpan.FromHours(organisation.ReminderHour) - calendar.TimeOfDay.ToTimeSpan();
        if (wait > TimeSpan.Zero)
            return new Reading { Today = today, BeginsIn = wait };

        DailyRoutineDay? kept = await db.DailyRoutineDays.AsNoTracking().SingleOrDefaultAsync(day => day.PersonId == personId && day.Day == today, cancellationToken);
        return new Reading { IsOn = true, Today = today, Kept = kept, Outcome = kept?.Outcome, Deadline = new DailyRoutineDeadline(organisation.DailyRoutineDeadline, organisation.DailyRoutineDeadline.ToTimeSpan() - calendar.TimeOfDay.ToTimeSpan(), organisation.DailyRoutineTimes.Warning) };
    }

    /// <summary>Whether the person with <paramref name="personId" /> is among those <paramref name="organisation" /> has the routine for.</summary>
    private async Task<bool> HasRoutineAsync(long personId, Organisation organisation, CancellationToken cancellationToken) => organisation.DailyRoutineAudience == DailyRoutineAudience.Everyone
        ? !await db.OnlyGuests().AnyAsync(person => person.Id == personId, cancellationToken)
        : await db.TeamMemberships.OfTeamsInUse().AnyAsync(membership => membership.PersonId == personId && membership.Role != TeamRole.Guest && organisation.DailyRoutineTeamIds.Contains(membership.TeamId), cancellationToken);

    /// <summary>How many things are left in <paramref name="asked" />; one while no work is planned from its day on, or its update is not saved.</summary>
    private async Task<int> CountLeftAsync(StepOfDay asked, CancellationToken cancellationToken)
    {
        (long personId, DailyRoutineStep step, DateOnly today) = asked;
        IQueryable<TaskItem> assigned = db.Tasks.Where(task => task.AssigneeId == personId);
        return step switch
        {
            DailyRoutineStep.Inbox => await CountNewAsync(personId, cancellationToken),
            DailyRoutineStep.LateTasks => await assigned.CountAsync(db.IsLateOn(today), cancellationToken),
            DailyRoutineStep.Answers => await CountAnswersAsync(personId, cancellationToken),
            DailyRoutineStep.PlannedWork => await assigned.AnyAsync(task => task.ClosedAt == null && (task.DueDate >= today || db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id)), cancellationToken) ? 0 : 1,
            DailyRoutineStep.TodaysUpdate => await db.TodaysUpdates.AnyAsync(update => update.PersonId == personId && update.Day == today, cancellationToken) ? 0 : 1,
            _ => throw new ArgumentOutOfRangeException(nameof(asked), step, "Nothing says when this step is done."),
        };
    }

    /// <summary>How many rows of the Inbox of the person with <paramref name="personId" /> are New.</summary>
    private async Task<int> CountNewAsync(long personId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeOfAsync(personId, cancellationToken);
        return (await inbox.ReadableBy(scope).ListedAt(clock.GetUtcNow()).CountNewAsync(cancellationToken)).Values.Sum();
    }

    /// <summary>How many verdicts and decisions My Tasks shows the person with <paramref name="personId" /> as owed.</summary>
    private async Task<int> CountAnswersAsync(long personId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeOfAsync(personId, cancellationToken);
        IQueryable<OwedAnswer> owed = await owedAnswers.QueryAskedAsync(personId, cancellationToken);
        return await owed.CountAsync(answer => (answer.Kind == OwedKind.Review || answer.Kind == OwedKind.Decision) && db.Tasks.Where(scope.Tasks).Any(task => task.Id == answer.TaskId), cancellationToken);
    }

    /// <summary>A person's routine as read.</summary>
    private sealed record Reading
    {
        /// <summary>Whether the person has the routine now.</summary>
        public bool IsOn { get; init; }

        /// <summary>The day it was read on.</summary>
        public DateOnly Today { get; init; }

        /// <summary>How long it is until the routine begins; null when it is not to come today.</summary>
        public TimeSpan? BeginsIn { get; init; }

        /// <summary>Today as it is kept; null when it is not.</summary>
        public DailyRoutineDay? Kept { get; init; }

        /// <summary>How the day stands by what is left; null when the person has no routine now.</summary>
        public DailyRoutineOutcome? Outcome { get; init; }

        public IReadOnlyList<DailyRoutineStepView> Steps { get; init; } = [];

        /// <summary>Today's deadline; null while the person has no routine.</summary>
        public DailyRoutineDeadline? Deadline { get; init; }

        /// <summary>Whether the day stands otherwise than it is kept.</summary>
        public bool ShouldKeep => Outcome != Kept?.Outcome;

        public DailyRoutineView ToView() => Outcome switch
        {
            DailyRoutineOutcome.Open => DailyRoutineView.Open(Steps, Deadline!),
            DailyRoutineOutcome.Finished => DailyRoutineView.Finished(Today, isSaid: Kept is { IsDoneSaid: true }),
            _ when BeginsIn is { } wait => DailyRoutineView.Beginning(wait),
            _ => DailyRoutineView.NONE,
        };
    }

    /// <summary>A step of the routine of the person with <paramref name="PersonId" /> on <paramref name="Today" />.</summary>
    private readonly record struct StepOfDay(long PersonId, DailyRoutineStep Step, DateOnly Today);
}
