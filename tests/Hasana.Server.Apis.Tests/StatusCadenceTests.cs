using System.Net;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class StatusCadenceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const char ISOLATE_START = '\u2068';
    private const char ISOLATE_END = '\u2069';
    private const int RACES = 3;
    private static readonly DateOnly FIRST_DUE = new(2026, 12, 31);
    private static readonly DateOnly SECOND_DUE = new(2027, 1, 14);
    private static readonly DateOnly RESTARTED_ON = new(2027, 1, 26);
    private static readonly DateOnly RESTARTED_DUE = new(2027, 2, 18);
    private static readonly TimeSpan HELD = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_studio, TeamRole.Lead));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Saleh", (_art, TeamRole.Dispatcher));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_owner_is_reminded_once_on_the_morning_the_first_update_falls_due_at_the_end_of_the_first_full_period()
    {
        Assert.Equal(new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: true, CanEdit: true), await Updates(_mona).GetCadenceAsync(_project, Ct));

        await CheckOnAsync(new DateOnly(2026, 12, 17));
        Assert.Empty(await RemindersAsync(_mona));
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);

        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE);

        InboxItemView reminder = Assert.Single(await RemindersAsync(_mona));
        Assert.Equal((NoticeKind.StatusUpdateDue, _project, $"A status update for {Isolated("Spring release")} is due today"), (reminder.Kind, reminder.ProjectId, reminder.Text));
        await SpeakArabicAsync(_mona);
        Assert.Equal($"تحديث حالة المشروع {Isolated("Spring release")} مستحق اليوم", Assert.Single(await RemindersAsync(_mona)).Text);
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", FIRST_DUE, IsLate: false)], (await TodayAsync(_mona)).StatusUpdates);
        Assert.False((await Updates(_omar).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Empty(await RemindersAsync(_sami));
        Assert.Empty((await TodayAsync(_sami)).StatusUpdates);
    }

    [Fact]
    public async Task A_missed_update_is_Status_late_and_the_owning_team_s_lead_and_Dispatchers_are_told_once()
    {
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(FIRST_DUE.AddDays(15));

        Assert.True((await Updates(_omar).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", new DateOnly(2027, 1, 14), IsLate: true)], (await TodayAsync(_mona)).StatusUpdates);
        foreach (TestWorkspace.Member leader in new[] { _sami, _dina })
        {
            InboxItemView told = Assert.Single(await ActivityAsync(leader));
            Assert.Equal((NoticeKind.StatusLate, _project, $"The project {Isolated("Spring release")} is status late"), (told.Kind, told.ProjectId, told.Text));
        }

        await SpeakArabicAsync(_sami);
        Assert.Equal($"تأخر تحديث حالة المشروع {Isolated("Spring release")}", Assert.Single(await ActivityAsync(_sami)).Text);

        Assert.Empty(await ActivityAsync(_lina));
        Assert.Empty(await ActivityAsync(_mona));
    }

    [Fact]
    public async Task Any_update_in_the_period_counts_and_a_later_one_ends_the_late_mark()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await PostAsync(StatusUpdateValue.AtRisk);
        await CheckOnAsync(FIRST_DUE);

        Assert.Empty(await RemindersAsync(_mona));
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);

        await CheckOnAsync(new DateOnly(2027, 1, 15));
        Assert.True((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        await PostAsync(StatusUpdateValue.OnTrack);

        Assert.False((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);
    }

    [Fact]
    public async Task On_hold_Complete_and_Dropped_stop_reminders_and_the_late_mark_until_a_later_update()
    {
        DateOnly postOn = new(2026, 12, 21);
        foreach (StatusUpdateValue stopping in new[] { StatusUpdateValue.OnHold, StatusUpdateValue.Complete, StatusUpdateValue.Dropped })
        {
            await CheckOnAsync(postOn);
            await PostAsync(stopping);
            await CheckOnAsync(postOn.AddDays(10));
            await CheckOnAsync(postOn.AddDays(40));

            Assert.False((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
            Assert.Empty((await TodayAsync(_mona)).StatusUpdates);
            Assert.Empty(await RemindersAsync(_mona));
            Assert.Empty(await ActivityAsync(_sami));
            postOn = postOn.AddDays(41);
        }

        await PostAsync(StatusUpdateValue.OnTrack);
        await CheckOnAsync(postOn.AddDays(40));

        Assert.True((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_sami));
    }

    [Fact]
    public async Task A_late_spell_after_a_later_update_tells_the_leaders_again()
    {
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await PostAsync(StatusUpdateValue.OnTrack);
        await CheckOnAsync(new DateOnly(2027, 1, 29));

        Assert.Equal(2, (await ActivityAsync(_sami)).Count(item => item.Kind == NoticeKind.StatusLate));
    }

    [Fact]
    public async Task With_no_owner_the_team_s_own_lead_and_Dispatchers_are_reminded_and_with_no_leaders_the_nearest_lead_above_is_reminded_and_told()
    {
        long print = await _workspace.CreateTeamAsync("Print", _studio);
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (print, TeamRole.Member));
        long flyers = await huda.CreateProjectAsync("Flyers", print);
        await _mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _project, PersonId = null }, Ct);
        await huda.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = flyers, PersonId = null }, Ct);

        await CheckOnAsync(FIRST_DUE);

        foreach (TestWorkspace.Member leader in new[] { _sami, _dina })
        {
            Assert.Equal(_project, Assert.Single(await RemindersAsync(leader)).ProjectId);
            Assert.Equal([_project], (await TodayAsync(leader)).StatusUpdates.Select(owed => owed.ProjectId));
        }

        InboxItemView above = Assert.Single(await RemindersAsync(_lina));
        Assert.Equal((NoticeKind.StatusUpdateDue, flyers), (above.Kind, above.ProjectId));
        Assert.Equal([flyers], (await TodayAsync(_lina)).StatusUpdates.Select(owed => owed.ProjectId));
        Assert.Empty(await RemindersAsync(_mona));
        Assert.Empty(await RemindersAsync(huda));

        await CheckOnAsync(FIRST_DUE.AddDays(1));

        Assert.Equal([flyers], (await ActivityAsync(_lina)).Where(item => item.Kind == NoticeKind.StatusLate).Select(item => item.ProjectId));
    }

    [Fact]
    public async Task Whoever_works_on_the_team_s_projects_sets_the_cadence_which_starts_over_and_is_recorded()
    {
        await CheckOnAsync(FIRST_DUE);
        await Updates(_sami).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Weekly }, Ct);
        await Updates(_sami).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Weekly }, Ct);

        await CheckOnAsync(FIRST_DUE.AddDays(1));
        Assert.False((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        await CheckOnAsync(new DateOnly(2027, 1, 7));
        Assert.Equal(2, (await RemindersAsync(_mona)).Count);
        await CheckOnAsync(new DateOnly(2027, 1, 8));
        Assert.True((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);

        await Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Off }, Ct);

        Assert.False((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);
        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(BrowserOf(_mona)).GetActivityAsync(_project, Ct);
        Assert.Equal(
            [("Mona Al-Saud", StatusCadence.Weekly, StatusCadence.Off), ("Sami Nasser", StatusCadence.EveryTwoWeeks, StatusCadence.Weekly)],
            activity.Where(entry => entry.Kind == ProjectActivityKind.StatusCadenceChanged).Select(entry => (entry.Actor.Name, entry.FromCadence!.Value, entry.ToCadence!.Value)));
    }

    [Fact]
    public async Task A_cadence_changed_while_Status_late_keeps_the_late_mark_until_an_update_and_the_new_cadence_applies_from_it()
    {
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Weekly }, Ct);
        await Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Monthly }, Ct);
        await CheckOnAsync(FIRST_DUE.AddDays(2));

        Assert.True((await Updates(_omar).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", FIRST_DUE, IsLate: true)], (await TodayAsync(_mona)).StatusUpdates);
        Assert.Single(await ActivityAsync(_sami));

        await PostAsync(StatusUpdateValue.OnTrack);
        Assert.False((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        await CheckOnAsync(new DateOnly(2027, 1, 28));
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);
        await CheckOnAsync(new DateOnly(2027, 2, 28));
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", new DateOnly(2027, 2, 28), IsLate: false)], (await TodayAsync(_mona)).StatusUpdates);
    }

    [Fact]
    public async Task A_due_day_while_Status_late_reminds_the_owner_again_and_tells_the_leaders_nothing_more()
    {
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(SECOND_DUE);
        await CheckOnAsync(SECOND_DUE);

        Assert.Equal([SECOND_DUE, FIRST_DUE], (await RemindersAsync(_mona)).Select(item => DateOnly.FromDateTime(item.At.UtcDateTime)));
        Assert.Single(await ActivityAsync(_sami));
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", FIRST_DUE, IsLate: true)], (await TodayAsync(_mona)).StatusUpdates);
    }

    [Fact]
    public async Task The_reminder_waits_for_eight_in_the_morning_of_the_due_day_in_the_organisation_s_time_zone_while_the_late_mark_does_not()
    {
        await CheckAtAsync(FIRST_DUE.AddDays(-1), new TimeOnly(21, 0));
        await CheckAtAsync(FIRST_DUE, new TimeOnly(4, 59));
        Assert.Empty(await RemindersAsync(_mona));

        await CheckAtAsync(FIRST_DUE, new TimeOnly(5, 0));
        Assert.Equal(_project, Assert.Single(await RemindersAsync(_mona)).ProjectId);

        await CheckAtAsync(FIRST_DUE.AddDays(1), new TimeOnly(0, 0));
        Assert.Single(await ActivityAsync(_sami));
        Assert.True((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
    }

    [Fact]
    public async Task A_monthly_update_is_due_on_the_last_Working_day_of_the_next_month()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Monthly }, Ct);

        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(new DateOnly(2027, 1, 28));
        Assert.Empty(await RemindersAsync(_mona));
        await CheckOnAsync(new DateOnly(2027, 1, 31));
        Assert.Single(await RemindersAsync(_mona));
        await CheckOnAsync(new DateOnly(2027, 2, 1));

        Assert.True((await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_sami));
    }

    [Fact]
    public async Task Two_checks_at_once_on_a_due_day_while_late_remind_the_owner_once_and_tell_the_leaders_once()
    {
        for (int race = 0; race < RACES; race++)
        {
            DateOnly due = SECOND_DUE.AddDays(28 * race);
            MoveTo(due);

            await CheckWhileHeldAsync(checks: 2, _ => Task.CompletedTask);

            Assert.Single(await RemindersAsync(_mona), item => DateOnly.FromDateTime(item.At.UtcDateTime) == due);
            Assert.Equal(race + 1, (await ActivityAsync(_sami)).Count(item => item.Kind == NoticeKind.StatusLate));
            await PostAsync(StatusUpdateValue.OnTrack);
        }
    }

    [Fact]
    public async Task A_cadence_turned_off_while_a_check_runs_sends_nothing()
    {
        MoveTo(FIRST_DUE);

        await CheckWhileHeldAsync(checks: 1, db => db.Projects.Where(project => project.Id == _project)
            .ExecuteUpdateAsync(set => set.SetProperty(project => project.StatusCadence, StatusCadence.Off), Ct));

        Assert.Empty(await RemindersAsync(_mona));
    }

    [Fact]
    public async Task A_reader_who_may_not_work_on_the_project_and_a_Backlog_are_refused()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);

        Assert.Equal(new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: true, CanEdit: false), await Updates(_omar).GetCadenceAsync(_project, Ct));
        Assert.False((await Updates(_mona).GetCadenceAsync(backlog, Ct)).IsDelivery);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => Updates(_omar).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = StatusCadence.Monthly }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateNeedsDeliveryProject,
            () => Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = backlog, Cadence = StatusCadence.Monthly }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusCadence,
            () => Updates(_mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _project, Cadence = (StatusCadence)99 }, Ct));

        await CheckOnAsync(new DateOnly(2027, 3, 1));
        Assert.DoesNotContain(await ActivityAsync(_sami), item => item.ProjectId == backlog);
    }

    [Fact]
    public async Task An_archived_project_owes_nothing_and_bringing_it_back_starts_its_cadence_over()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = true }, Ct);
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(RESTARTED_ON);

        await AssertOwesNothingAsync();

        await Projects(_mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = false }, Ct);

        await AssertRestartedAsync();
    }

    [Theory]
    [InlineData(Reopening.FromTheMenu)]
    [InlineData(Reopening.ByAnotherStatus)]
    [InlineData(Reopening.ByEditingTheCompletingUpdate)]
    [InlineData(Reopening.ByDeletingTheCompletingUpdate)]
    public async Task A_completed_project_owes_nothing_and_reopening_it_starts_its_cadence_over(Reopening reopening)
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        long completing = await PostAsync(StatusUpdateValue.Complete);
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(RESTARTED_ON);

        await AssertOwesNothingAsync();

        await (reopening switch
        {
            Reopening.FromTheMenu => Projects(_mona).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _project, IsCompleted = false }, Ct),
            Reopening.ByAnotherStatus => PostAsync(StatusUpdateValue.OnTrack),
            Reopening.ByEditingTheCompletingUpdate => EditToOnTrackAsync(completing),
            _ => Updates(_mona).DeleteAsync(completing, Ct),
        });

        await AssertRestartedAsync();
    }

    /// <summary>Asserts the project owes nothing: no late mark, Today strip item, reminder or late notice.</summary>
    private async Task AssertOwesNothingAsync()
    {
        Assert.False((await Updates(_omar).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_mona)).StatusUpdates);
        Assert.Empty(await RemindersAsync(_mona));
        Assert.DoesNotContain(await ActivityAsync(_sami), item => item.Kind == NoticeKind.StatusLate);
    }

    /// <summary>
    ///     Asserts the cadence started over on <see cref="RESTARTED_ON" />, as for a new project: its fortnight owes nothing, so nothing is owed on the due day of
    ///     the fortnights counted from creation, and the first update is due at the end of the next fortnight and late the day after.
    /// </summary>
    private async Task AssertRestartedAsync()
    {
        await CheckOnAsync(RESTARTED_ON.AddDays(1));
        await CheckOnAsync(new DateOnly(2027, 2, 11));
        await AssertOwesNothingAsync();

        await CheckOnAsync(RESTARTED_DUE);
        Assert.Equal(_project, Assert.Single(await RemindersAsync(_mona)).ProjectId);
        Assert.Equal([new TodayStatusUpdate(_project, "Spring release", RESTARTED_DUE, IsLate: false)], (await TodayAsync(_mona)).StatusUpdates);

        await CheckOnAsync(RESTARTED_DUE.AddDays(1));
        Assert.True((await Updates(_omar).GetStatusUpdatesAsync(_project, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_sami), item => item.Kind == NoticeKind.StatusLate);
    }

    private async Task EditToOnTrackAsync(long statusUpdateId)
    {
        StatusUpdateContent seen = StatusUpdateContent.Of(await Updates(_mona).GetStatusUpdateAsync(statusUpdateId, Ct));
        await Updates(_mona).EditAsync(new StatusUpdateEditForm { StatusUpdateId = statusUpdateId, Previous = seen, Value = StatusUpdateValue.OnTrack, Title = "Week" }, Ct);
    }

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(BrowserOf(member));

    private static string Isolated(string name) => $"{ISOLATE_START}{name}{ISOLATE_END}";

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh and runs one check of the cadence job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        MoveTo(day);
        return _workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

    /// <summary>Moves the clock to <paramref name="utcTime" /> UTC on <paramref name="day" /> and runs one check of the cadence job.</summary>
    private Task CheckAtAsync(DateOnly day, TimeOnly utcTime)
    {
        _workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(utcTime), TimeSpan.Zero));
        return _workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh.</summary>
    private void MoveTo(DateOnly day) => _workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));

    /// <summary>Runs <paramref name="checks" /> checks of the cadence job at once while another change holds the project's row and makes <paramref name="change" />.</summary>
    private async Task CheckWhileHeldAsync(int checks, Func<HasanaDbContext, Task> change)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR NO KEY UPDATE", Ct);
        await change(db);
        Task running = Task.WhenAll(Enumerable.Range(0, checks).Select(_ => _workspace.Server.RunCheckAsync<StatusCadenceWorker>()));
        await Task.Delay(HELD, TimeProvider.System, Ct);
        await held.CommitAsync(Ct);
        await running;
    }

    private Task SpeakArabicAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IPersonLanguageService>(BrowserOf(member)).SaveAsync(Language.ARABIC, Ct);

    private Task<long> PostAsync(StatusUpdateValue value) =>
        Updates(_mona).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = value, Title = "Week", CurrentProgress = "Going.", NextSteps = "More." }, Ct);

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => _workspace.Server.CreateSessionBrowser(member.Id);

    private IStatusUpdateService Updates(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateService>(BrowserOf(member));

    private Task<TodayView> TodayAsync(TestWorkspace.Member member) => _workspace.Server.Api<IMyWorkService>(BrowserOf(member)).GetTodayAsync(Ct);

    private Task<IReadOnlyList<InboxItemView>> RemindersAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.AssignedToMe, Ct);

    private Task<IReadOnlyList<InboxItemView>> ActivityAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.Activity, Ct);

    /// <summary>How a test reopens a completed project.</summary>
    public enum Reopening
    {
        FromTheMenu,
        ByAnotherStatus,
        ByEditingTheCompletingUpdate,
        ByDeletingTheCompletingUpdate,
    }
}
