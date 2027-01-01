using Hasana.Application.Decisions;
using Hasana.Domain.Calendar;
using Hasana.Domain.GitHub;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which tasks the reminders of review and decision dates look at.</summary>
public sealed class ReviewReminderQueryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int MANY = 4;
    private const int TASKS = 600;
    private const int REACH = 9;
    private const int SEED = 20261208;

    private static readonly DateOnly MIDDLE = new(2026, 12, 9);

    /// <summary>Moments of each day at which it is another date in one of <see cref="TIME_ZONES" /> than in another.</summary>
    private static readonly TimeSpan[] TIMES = [new(5, 0, 0), new(10, 30, 0), new(21, 30, 0)];

    private static readonly string[] TIME_ZONES = ["Asia/Riyadh", "Pacific/Kiritimati", "America/Los_Angeles"];

    private static readonly DayOfWeek[][] WORK_WEEKS =
    [
        [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        [DayOfWeek.Wednesday],
        [DayOfWeek.Monday, DayOfWeek.Thursday],
        Enum.GetValues<DayOfWeek>(),
    ];

    private static readonly NoticeKind[] KINDS =
    [
        NoticeKind.ReviewDueSoon, NoticeKind.ReviewLate, NoticeKind.TeamReviewDueSoon, NoticeKind.TeamReviewLate, NoticeKind.ReviewLateForAuthor,
        NoticeKind.DecisionDueSoon, NoticeKind.DecisionLate, NoticeKind.TeamDecisionDueSoon, NoticeKind.TeamDecisionLate, NoticeKind.DecisionLateForAuthor,
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private readonly Random _random = new(SEED);

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _teamId;
    private long _projectId;
    private long[] _peopleIds = [];

    public async ValueTask InitializeAsync()
    {
        _workspace = await _queries.StartAloneAsync(postgres);
        _teamId = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_teamId, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_teamId, TeamRole.Member));
        _projectId = await _mona.CreateProjectAsync("Spring release", _teamId);
        _peopleIds = [_mona.Id, _huda.Id, (await _workspace.AddPersonAsync("Omar Salem")).Id];
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Reviews_and_decisions_whose_reminders_were_sent_take_no_more_queries_than_none()
    {
        int none = await _queries.OfAsync(RemindAsync);
        for (int number = 0; number < MANY; number++)
        {
            long task = await _mona.QuickAddAsync(_projectId, $"Poster {number}");
            if (number % 2 == 0)
                await _mona.RequestApprovalAsync(task, _huda);
            else
                await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which blue?", DeciderId = _huda.Id, AnswerBy = new DateOnly(2026, 12, 10) }, Ct);
        }

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        int first = await _queries.OfAsync(RemindAsync);
        int second = await _queries.OfAsync(RemindAsync);

        Assert.True(first > none + MANY);
        Assert.Equal(none, second);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(MANY / 2, await db.ReviewRounds.CountAsync(round => round.AuthorLateRemindedFor == round.DueDate, Ct));
        Assert.Equal(MANY / 2, await db.DecisionRounds.CountAsync(round => round.AuthorLateRemindedFor == round.AnswerBy, Ct));
    }

    [Fact]
    public async Task The_tasks_to_remind_of_are_those_whose_reviews_give_a_reminder_in_every_calendar()
    {
        await GenerateAsync();
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        List<TaskItem> open = await db.Tasks.AsNoTracking().Include(task => task.Project).Where(task => task.ClosedAt == null).ToListAsync(Ct);
        IReadOnlyDictionary<long, TaskReviewState> states = await scope.ServiceProvider.GetRequiredService<ITaskReviews>().ReadStatesAsync(open, Ct);
        ReminderMarks marks = ReminderMarks.Capture(states.Values);
        HashSet<(NoticeKind Kind, bool IsMirrored)> seen = new();
        foreach ((int number, DayOfWeek[] week) in WORK_WEEKS.Index())
        {
            for (int day = 0; day < WorkingCalendar.DAYS_IN_WEEK; day++)
            {
                TimeSpan time = TIMES[(number + day) % TIMES.Length];
                foreach (string timeZone in TIME_ZONES)
                {
                    WorkingCalendar calendar = new(new CalendarSettings(week, timeZone), new FakeTimeProvider(new DateTimeOffset(MIDDLE.AddDays(day - 3).ToDateTime(TimeOnly.FromTimeSpan(time)), TimeSpan.Zero)));
                    await CompareAsync(new CalendarCheck(db, states, calendar, seen));
                    marks.Restore();
                }
            }
        }

        Assert.Equal(KINDS.Order(), seen.Select(given => given.Kind).Distinct().Order());
        Assert.Contains((NoticeKind.ReviewLateForAuthor, true), seen);
    }

    /// <summary>Compares the query with what the reviews of every open task give, and adds to <paramref name="check" /> the kinds given and whether GitHub decides their rounds.</summary>
    private static async Task CompareAsync(CalendarCheck check)
    {
        List<long> expected = new();
        foreach ((long taskId, TaskReviewState state) in check.States)
        {
            List<Reminder> reminders = (state.Work?.Deliverables ?? []).SelectMany(deliverable => deliverable.TakeReminders(check.Calendar))
                .Concat(state.DecisionRequests.SelectMany(decision => decision.TakeReminders(check.Calendar))).ToList();
            if (reminders.Count > 0)
                expected.Add(taskId);

            check.Seen.UnionWith(reminders.Select(reminder => (reminder.Kind, reminder.ReviewRound is { IsMirrored: true })));
        }

        Assert.Equal(expected.Order(), (await check.Db.TasksToRemindOf(check.Calendar).ToListAsync(Ct)).Order());
    }

    private Task RemindAsync() => _workspace.Server.RunCheckAsync<ReviewReminderWorker>();

    private async Task GenerateAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        for (int number = 0; number < TASKS; number++)
        {
            TaskItem task = new() { ProjectId = _projectId, Name = $"Task {number}", Status = WorkStatus.InReview, CreatedAt = At(MIDDLE), Position = number };
            if (Chance(10))
                task.ClosedAt = At(MIDDLE);

            if (Chance(10))
                task.DeletedAt = At(MIDDLE);

            if (Chance(60))
                task.Review = NewReview();

            if (task.Review is null || Chance(20))
                task.DecisionRequests.AddRange(Enumerable.Range(0, _random.Next(1, 3)).Select(_ => NewDecision()));

            new TaskReviewState(task.Review, task.DecisionRequests, IsCompletedByApproval: true).NoteAwaited();
            db.Tasks.Add(task);
        }

        await db.SaveChangesAsync(Ct);
    }

    private WorkReview NewReview()
    {
        WorkReview review = new();
        for (int count = _random.Next(1, 3); count > 0; count--)
        {
            Deliverable deliverable = new();
            bool isMirrored = Chance(30);
            if (isMirrored)
                deliverable.PullRequest = new PullRequest { Owner = "alnoor", Repository = "site", Number = count, IsDraft = Chance(30) };

            long[] reviewers = _peopleIds.Where(_ => Chance(60)).ToArray();
            ApprovalRule rule = Pick(Enum.GetValues<ApprovalRule>());
            deliverable.Apply(new DeliverableTerms($"Part {count}", Chance(20), reviewers, reviewers.Where(_ => Chance(30)).ToArray(), rule, _random.Next(1, 4), Chance(40) ? _teamId : null));
            review.Add(deliverable, NewStart(isMirrored));
            Answer(review, deliverable);
            if (Chance(30))
            {
                review.Submit(deliverable, NewStart(isMirrored));
                Answer(review, deliverable);
            }

            foreach (ReviewReviewer reviewer in deliverable.Reviewers)
                Remind(reviewer, deliverable.CurrentRound.DueDate);
        }

        return review;
    }

    private RoundStart NewStart(bool isMirrored) => new(Pick(_peopleIds), At(MIDDLE), Chance(50), Chance(10), new ReviewDue(NewDate(), 2)) { IsMirrored = isMirrored };

    /// <summary>Has reviewers answer the current round, or GitHub, and its attachments change, each perhaps, and notes who was reminded of it.</summary>
    private void Answer(WorkReview review, Deliverable deliverable)
    {
        ReviewRound round = deliverable.CurrentRound;
        round.MirroredOutcome = Chance(60) ? ReviewOutcome.Pending : Pick(Enum.GetValues<ReviewOutcome>());
        foreach (ReviewReviewer reviewer in deliverable.Reviewers.Where(_ => Chance(35)))
            review.Answer(deliverable, new ReviewVerdict { ReviewerId = reviewer.PersonId, Kind = Pick(Enum.GetValues<Verdict>()), At = At(MIDDLE) });

        if (Chance(20))
            review.ChangeAttachments(deliverable);

        Remind(round, round.DueDate);
        round.AuthorLateRemindedFor = NewMark(round.DueDate);
    }

    private DecisionRequest NewDecision()
    {
        DecisionRequest request = new();
        Ask(request);
        if (Chance(30))
        {
            request.CurrentRound.Outcome = DecisionOutcome.RevisionAsked;
            Ask(request);
        }

        DecisionRound round = request.CurrentRound;
        if (Chance(30))
            round.Outcome = Pick(Enum.GetValues<DecisionOutcome>());

        if (Chance(10))
            round.EndedAt = At(MIDDLE);

        return request;
    }

    private void Ask(DecisionRequest request)
    {
        bool isOfTeam = Chance(40);
        request.Ask(new DecisionTerms("Which blue?", string.Empty, [], isOfTeam ? null : Pick(_peopleIds), new ReviewDue(NewDate(), 2), isOfTeam ? _teamId : null), new DecisionStart(Pick(_peopleIds), At(MIDDLE)));
        DecisionRound round = request.CurrentRound;
        Remind(round, round.AnswerBy);
        round.AuthorLateRemindedFor = NewMark(round.AnswerBy);
    }

    private void Remind(IReminded waited, DateOnly date) => (waited.DueSoonRemindedFor, waited.LateRemindedFor) = (NewMark(date), NewMark(date));

    /// <summary>What someone was last reminded of: mostly <paramref name="date" />, else another date or none.</summary>
    private DateOnly? NewMark(DateOnly date) => Chance(70) ? date : Chance(50) ? NewDate() : null;

    private DateOnly NewDate() => MIDDLE.AddDays(_random.Next(-REACH, REACH + 1));

    private bool Chance(int percent) => _random.Next(100) < percent;

    private T Pick<T>(IReadOnlyList<T> choices) => choices[_random.Next(choices.Count)];

    private static DateTimeOffset At(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private sealed record CalendarCheck(HasanaDbContext Db, IReadOnlyDictionary<long, TaskReviewState> States, WorkingCalendar Calendar, HashSet<(NoticeKind Kind, bool IsMirrored)> Seen);

    /// <summary>The reminder dates held on a set of review states before a calendar check, restored after it.</summary>
    private sealed class ReminderMarks(List<(IReminded Target, DateOnly? DueSoon, DateOnly? Late)> waited, List<(IAuthorReminded Target, DateOnly? AuthorLate)> authors)
    {
        public static ReminderMarks Capture(IEnumerable<TaskReviewState> states)
        {
            List<(IReminded, DateOnly?, DateOnly?)> waited = [];
            List<(IAuthorReminded, DateOnly?)> authors = [];
            foreach (TaskReviewState state in states)
            {
                foreach (Deliverable deliverable in state.Work?.Deliverables ?? [])
                {
                    foreach (ReviewReviewer reviewer in deliverable.Reviewers)
                        AddWaited(reviewer);

                    ReviewRound round = deliverable.CurrentRound;
                    AddWaited(round);
                    authors.Add((round, round.AuthorLateRemindedFor));
                }

                foreach (DecisionRequest decision in state.DecisionRequests)
                {
                    DecisionRound round = decision.CurrentRound;
                    AddWaited(round);
                    authors.Add((round, round.AuthorLateRemindedFor));
                }
            }

            return new ReminderMarks(waited, authors);

            void AddWaited(IReminded target) => waited.Add((target, target.DueSoonRemindedFor, target.LateRemindedFor));
        }

        public void Restore()
        {
            foreach ((IReminded target, DateOnly? dueSoon, DateOnly? late) in waited)
                (target.DueSoonRemindedFor, target.LateRemindedFor) = (dueSoon, late);

            foreach ((IAuthorReminded target, DateOnly? authorLate) in authors)
                target.AuthorLateRemindedFor = authorLate;
        }
    }
}
