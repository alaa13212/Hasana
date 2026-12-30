using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Net;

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

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ArtTeamCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_owner_is_reminded_once_on_the_morning_the_first_update_falls_due_at_the_end_of_the_first_full_period()
    {
        Assert.Equal(new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: true, CanEdit: true), await Updates(_cast.Mona).GetCadenceAsync(_cast.ProjectId, Ct));

        await CheckOnAsync(new DateOnly(2026, 12, 17));
        Assert.Empty(await RemindersAsync(_cast.Mona));
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);

        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE);

        InboxItemView reminder = Assert.Single(await RemindersAsync(_cast.Mona));
        Assert.Equal((NoticeKind.StatusUpdateDue, _cast.ProjectId, $"A status update for {Isolated("Spring release")} is due"), (reminder.Kind, reminder.ProjectId, reminder.Text));
        await SpeakArabicAsync(_cast.Mona);
        Assert.Equal($"تحديث حالة المشروع {Isolated("Spring release")} مستحق", Assert.Single(await RemindersAsync(_cast.Mona)).Text);
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", FIRST_DUE, IsLate: false)], (await TodayAsync(_cast.Mona)).StatusUpdates);
        Assert.False((await Updates(_cast.Omar).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Empty(await RemindersAsync(_cast.Sami));
        Assert.Empty((await TodayAsync(_cast.Sami)).StatusUpdates);
    }

    [Fact]
    public async Task A_missed_update_is_Status_late_and_the_owning_team_s_lead_and_Dispatchers_are_told_once()
    {
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(FIRST_DUE.AddDays(15));

        Assert.True(await IsLateWhereverItsStatusShowsAsync());
        Assert.True((await Updates(_cast.Omar).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", new DateOnly(2027, 1, 14), IsLate: true)], (await TodayAsync(_cast.Mona)).StatusUpdates);
        foreach (TestWorkspace.Member leader in new[] { _cast.Sami, _cast.Dina })
        {
            InboxItemView told = Assert.Single(await ActivityAsync(leader));
            Assert.Equal((NoticeKind.StatusLate, _cast.ProjectId, $"The status update for the project {Isolated("Spring release")} is late"), (told.Kind, told.ProjectId, told.Text));
        }

        await SpeakArabicAsync(_cast.Sami);
        Assert.Equal($"تأخر تحديث حالة المشروع {Isolated("Spring release")}", Assert.Single(await ActivityAsync(_cast.Sami)).Text);

        Assert.Empty(await ActivityAsync(_cast.Lina));
        Assert.Empty(await ActivityAsync(_cast.Mona));
    }

    [Fact]
    public async Task Any_update_in_the_period_counts_and_a_later_one_ends_the_late_mark()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await PostAsync(StatusUpdateValue.AtRisk);
        await CheckOnAsync(FIRST_DUE);

        Assert.Empty(await RemindersAsync(_cast.Mona));
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);

        await CheckOnAsync(new DateOnly(2027, 1, 15));
        Assert.True((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        await PostAsync(StatusUpdateValue.OnTrack);

        Assert.False(await IsLateWhereverItsStatusShowsAsync());
        Assert.False((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);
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

            Assert.False((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
            Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);
            Assert.Empty(await RemindersAsync(_cast.Mona));
            Assert.Empty(await ActivityAsync(_cast.Sami));
            postOn = postOn.AddDays(41);
        }

        await PostAsync(StatusUpdateValue.OnTrack);
        await CheckOnAsync(postOn.AddDays(40));

        Assert.True((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_cast.Sami));
    }

    [Fact]
    public async Task A_late_spell_after_a_later_update_tells_the_leaders_again()
    {
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await PostAsync(StatusUpdateValue.OnTrack);
        await CheckOnAsync(new DateOnly(2027, 1, 29));

        InboxItemView told = Assert.Single(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate);
        Assert.Equal((new DateOnly(2027, 1, 29), false), (DateOnly.FromDateTime(told.At.UtcDateTime), told.Standing.IsSettled));
    }

    [Fact]
    public async Task What_told_a_leader_of_a_late_update_is_dealt_with_once_the_owner_posts_one()
    {
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        Assert.False(Assert.Single(await ActivityAsync(_cast.Sami)).Standing.IsSettled);

        await PostAsync(StatusUpdateValue.OnTrack);

        Assert.True(Assert.Single(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate).Standing.IsSettled);
    }

    [Fact]
    public async Task With_no_owner_the_team_s_own_lead_and_Dispatchers_are_reminded_and_with_no_leaders_the_nearest_lead_above_is_reminded_and_told()
    {
        long print = await _cast.Workspace.CreateTeamAsync("Print", _cast.StudioId);
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (print, TeamRole.Member));
        long flyers = await huda.CreateProjectAsync("Flyers", print);
        await _cast.Mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _cast.ProjectId, PersonId = null }, Ct);
        await huda.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = flyers, PersonId = null }, Ct);

        await CheckOnAsync(FIRST_DUE);

        foreach (TestWorkspace.Member leader in new[] { _cast.Sami, _cast.Dina })
        {
            Assert.Equal(_cast.ProjectId, Assert.Single(await RemindersAsync(leader)).ProjectId);
            Assert.Equal([_cast.ProjectId], (await TodayAsync(leader)).StatusUpdates.Select(owed => owed.ProjectId));
        }

        InboxItemView above = Assert.Single(await RemindersAsync(_cast.Lina));
        Assert.Equal((NoticeKind.StatusUpdateDue, flyers), (above.Kind, above.ProjectId));
        Assert.Equal([flyers], (await TodayAsync(_cast.Lina)).StatusUpdates.Select(owed => owed.ProjectId));
        Assert.Empty(await RemindersAsync(_cast.Mona));
        Assert.Empty(await RemindersAsync(huda));

        await CheckOnAsync(FIRST_DUE.AddDays(1));

        InboxItemView late = Assert.Single(await RemindersAsync(_cast.Lina));
        Assert.Equal((NoticeKind.OwedStatusLate, flyers, $"The status update you owe for {Isolated("Flyers")} is late", false), (late.Kind, late.ProjectId, late.Text, late.Standing.IsSettled));
        Assert.DoesNotContain(await ActivityAsync(_cast.Lina), item => item.Kind == NoticeKind.StatusLate);
    }

    [Fact]
    public async Task A_lead_who_owns_the_project_has_one_item_that_waits_from_the_reminder_through_the_late_word_until_the_update_and_keeps_what_they_archived()
    {
        await _cast.Mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _cast.ProjectId, PersonId = _cast.Sami.Id }, Ct);
        await CheckOnAsync(FIRST_DUE);
        long reminded = Assert.Single(await RemindersAsync(_cast.Sami)).Id;
        IInboxService inbox = _cast.Workspace.Server.Api<IInboxService>(BrowserOf(_cast.Sami));

        await CheckOnAsync(FIRST_DUE.AddDays(1));

        InboxItemView late = Assert.Single(await RemindersAsync(_cast.Sami));
        Assert.Equal((reminded, NoticeKind.OwedStatusLate, false), (late.Id, late.Kind, late.Standing.IsSettled));
        Assert.DoesNotContain(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate);

        await inbox.ArchiveAsync(late.Id);
        await CheckOnAsync(SECOND_DUE);

        InboxItemView again = Assert.Single(await RemindersAsync(_cast.Sami));
        Assert.Equal(NoticeKind.StatusUpdateDue, again.Kind);
        Assert.NotEqual(late.Id, again.Id);
        Assert.Equal((late.Id, NoticeKind.OwedStatusLate), Assert.Single((await inbox.GetArchivedAsync(Ct)).Select(item => (item.Id, item.Kind))));
    }

    [Fact]
    public async Task Whoever_works_on_the_team_s_projects_sets_the_cadence_which_starts_over_and_is_recorded()
    {
        await CheckOnAsync(FIRST_DUE);
        await Updates(_cast.Sami).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Weekly }, Ct);
        await Updates(_cast.Sami).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Weekly }, Ct);

        await CheckOnAsync(FIRST_DUE.AddDays(1));
        Assert.False((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        await CheckOnAsync(new DateOnly(2027, 1, 7));
        Assert.Equal(new DateOnly(2027, 1, 7), DateOnly.FromDateTime(Assert.Single(await RemindersAsync(_cast.Mona)).At.UtcDateTime));
        await CheckOnAsync(new DateOnly(2027, 1, 8));
        Assert.True((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);

        await Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Off }, Ct);

        Assert.False((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);
        IReadOnlyList<ProjectActivityView> activity = await _cast.Workspace.Server.Api<IProjectOverviewService>(BrowserOf(_cast.Mona)).GetActivityAsync(_cast.ProjectId, Ct);
        Assert.Equal(
            [("Mona Al-Saud", StatusCadence.Weekly, StatusCadence.Off), ("Sami Nasser", StatusCadence.EveryTwoWeeks, StatusCadence.Weekly)],
            activity.Where(entry => entry.Kind == ProjectActivityKind.StatusCadenceChanged).Select(entry => (entry.Actor.Name, entry.FromCadence!.Value, entry.ToCadence!.Value)));
    }

    [Fact]
    public async Task A_cadence_changed_while_Status_late_keeps_the_late_mark_until_an_update_and_the_new_cadence_applies_from_it()
    {
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Weekly }, Ct);
        await Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Monthly }, Ct);
        await CheckOnAsync(FIRST_DUE.AddDays(2));

        Assert.True((await Updates(_cast.Omar).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", FIRST_DUE, IsLate: true)], (await TodayAsync(_cast.Mona)).StatusUpdates);
        Assert.Single(await ActivityAsync(_cast.Sami));

        await PostAsync(StatusUpdateValue.OnTrack);
        Assert.False((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        await CheckOnAsync(new DateOnly(2027, 1, 28));
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);
        await CheckOnAsync(new DateOnly(2027, 2, 28));
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", new DateOnly(2027, 2, 28), IsLate: false)], (await TodayAsync(_cast.Mona)).StatusUpdates);
    }

    [Fact]
    public async Task A_due_day_while_Status_late_reminds_the_owner_again_and_tells_the_leaders_nothing_more()
    {
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(SECOND_DUE);
        await CheckOnAsync(SECOND_DUE);

        Assert.Equal([SECOND_DUE], (await RemindersAsync(_cast.Mona)).Select(item => DateOnly.FromDateTime(item.At.UtcDateTime)));
        Assert.Single(await ActivityAsync(_cast.Sami));
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", FIRST_DUE, IsLate: true)], (await TodayAsync(_cast.Mona)).StatusUpdates);
    }

    [Fact]
    public async Task The_reminder_comes_as_the_due_day_starts_in_the_organisation_s_time_zone_and_no_longer_waits_once_an_update_is_posted()
    {
        await CheckAtAsync(FIRST_DUE.AddDays(-1), new TimeOnly(20, 59));
        Assert.Empty(await RemindersAsync(_cast.Mona));

        await CheckAtAsync(FIRST_DUE.AddDays(-1), new TimeOnly(21, 0));
        InboxItemView reminder = Assert.Single(await RemindersAsync(_cast.Mona));
        Assert.Equal((_cast.ProjectId, false), (reminder.ProjectId, reminder.Standing.IsSettled));

        await CheckAtAsync(FIRST_DUE, new TimeOnly(21, 0));
        Assert.Single(await ActivityAsync(_cast.Sami));
        Assert.True((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.False(Assert.Single(await RemindersAsync(_cast.Mona)).Standing.IsSettled);

        await PostAsync(StatusUpdateValue.OnTrack);
        Assert.True(Assert.Single(await RemindersAsync(_cast.Mona)).Standing.IsSettled);
    }

    [Fact]
    public async Task A_reminder_no_longer_waits_for_the_former_owner_once_the_project_has_another()
    {
        await CheckOnAsync(FIRST_DUE);
        Assert.False(Assert.Single(await RemindersAsync(_cast.Mona)).Standing.IsSettled);

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await db.Projects.Where(project => project.Id == _cast.ProjectId).ExecuteUpdateAsync(set => set.SetProperty(project => project.OwnerId, _cast.Omar.Id), Ct);

        Assert.True(Assert.Single(await RemindersAsync(_cast.Mona)).Standing.IsSettled);
    }

    [Fact]
    public async Task A_monthly_update_is_due_on_the_last_Working_day_of_the_next_month()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Monthly }, Ct);

        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(new DateOnly(2027, 1, 28));
        Assert.Empty(await RemindersAsync(_cast.Mona));
        await CheckOnAsync(new DateOnly(2027, 1, 31));
        Assert.Single(await RemindersAsync(_cast.Mona));
        await CheckOnAsync(new DateOnly(2027, 2, 1));

        Assert.True((await Updates(_cast.Mona).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_cast.Sami));
    }

    [Fact]
    public async Task Two_checks_at_once_on_a_due_day_while_late_remind_the_owner_once_and_tell_the_leaders_once()
    {
        for (int race = 0; race < RACES; race++)
        {
            DateOnly due = SECOND_DUE.AddDays(28 * race);
            _cast.MoveTo(due);

            await CheckWhileHeldAsync(checks: 2, _ => Task.CompletedTask);

            Assert.Single(await RemindersAsync(_cast.Mona), item => DateOnly.FromDateTime(item.At.UtcDateTime) == due);
            Assert.Single(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate && DateOnly.FromDateTime(item.At.UtcDateTime) == due);
            await PostAsync(StatusUpdateValue.OnTrack);
        }
    }

    [Fact]
    public async Task A_cadence_turned_off_while_a_check_runs_sends_nothing()
    {
        _cast.MoveTo(FIRST_DUE);

        await CheckWhileHeldAsync(checks: 1, db => db.Projects.Where(project => project.Id == _cast.ProjectId)
            .ExecuteUpdateAsync(set => set.SetProperty(project => project.StatusCadence, StatusCadence.Off), Ct));

        Assert.Empty(await RemindersAsync(_cast.Mona));
    }

    [Fact]
    public async Task A_reader_who_may_not_work_on_the_project_and_a_Backlog_are_refused()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Chores", _cast.ArtId);

        Assert.Equal(new StatusCadenceView(StatusCadence.EveryTwoWeeks, IsDelivery: true, CanEdit: false), await Updates(_cast.Omar).GetCadenceAsync(_cast.ProjectId, Ct));
        Assert.False((await Updates(_cast.Mona).GetCadenceAsync(backlog, Ct)).IsDelivery);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => Updates(_cast.Omar).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = StatusCadence.Monthly }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateNeedsDeliveryProject,
            () => Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = backlog, Cadence = StatusCadence.Monthly }, Ct));
        foreach (StatusCadence other in new[] { StatusCadence.Quarterly, (StatusCadence)99 })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusCadence,
                () => Updates(_cast.Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = _cast.ProjectId, Cadence = other }, Ct));
        }

        await CheckOnAsync(new DateOnly(2027, 3, 1));
        Assert.DoesNotContain(await ActivityAsync(_cast.Sami), item => item.ProjectId == backlog);
    }

    [Fact]
    public async Task An_archived_project_owes_nothing_and_bringing_it_back_starts_its_cadence_over()
    {
        await CheckOnAsync(new DateOnly(2026, 12, 21));
        await Projects(_cast.Mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = true }, Ct);
        await CheckOnAsync(FIRST_DUE);
        await CheckOnAsync(FIRST_DUE.AddDays(1));
        await CheckOnAsync(RESTARTED_ON);

        await AssertOwesNothingAsync();

        await Projects(_cast.Mona).SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = false }, Ct);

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
            Reopening.FromTheMenu => Projects(_cast.Mona).SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId, IsCompleted = false }, Ct),
            Reopening.ByAnotherStatus => PostAsync(StatusUpdateValue.OnTrack),
            Reopening.ByEditingTheCompletingUpdate => EditToOnTrackAsync(completing),
            _ => Updates(_cast.Mona).DeleteAsync(completing, Ct),
        });

        await AssertRestartedAsync();
    }

    /// <summary>Whether the project is Status late in the project lists, a search and its Overview, which all have to agree.</summary>
    private async Task<bool> IsLateWhereverItsStatusShowsAsync()
    {
        IProjectService projects = Projects(_cast.Omar);
        SearchResults found = await _cast.Workspace.Server.Api<ISearchService>(BrowserOf(_cast.Omar)).SearchAsync(new SearchForm { Text = "find:projects Spring release" }, Ct);
        ProjectOverview overview = await _cast.Workspace.Server.Api<IProjectOverviewService>(BrowserOf(_cast.Omar)).GetOverviewAsync(_cast.ProjectId, Ct);
        bool[] marks =
        [
            .. new[] { await projects.GetProjectsAsync(Ct), await projects.GetActiveProjectsAsync(Ct), found.Projects.Items }.Select(listed => listed.Single(project => project.Id == _cast.ProjectId).Status.IsLate),
            overview.Headline!.Status.IsLate,
        ];
        return Assert.Single(marks.Distinct());
    }

    /// <summary>Asserts the project owes nothing: no late mark, Today strip item, reminder or late notice.</summary>
    private async Task AssertOwesNothingAsync()
    {
        Assert.False((await Updates(_cast.Omar).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Empty((await TodayAsync(_cast.Mona)).StatusUpdates);
        Assert.Empty(await RemindersAsync(_cast.Mona));
        Assert.DoesNotContain(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate);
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
        Assert.Equal(_cast.ProjectId, Assert.Single(await RemindersAsync(_cast.Mona)).ProjectId);
        Assert.Equal([new TodayStatusUpdate(_cast.ProjectId, "Spring release", RESTARTED_DUE, IsLate: false)], (await TodayAsync(_cast.Mona)).StatusUpdates);

        await CheckOnAsync(RESTARTED_DUE.AddDays(1));
        Assert.True((await Updates(_cast.Omar).GetStatusUpdatesAsync(_cast.ProjectId, Ct)).IsStatusLate);
        Assert.Single(await ActivityAsync(_cast.Sami), item => item.Kind == NoticeKind.StatusLate);
    }

    private async Task EditToOnTrackAsync(long statusUpdateId)
    {
        StatusUpdateContent<StatusUpdateValue> seen = StatusUpdateContent<StatusUpdateValue>.Of(await Updates(_cast.Mona).GetStatusUpdateAsync(statusUpdateId, Ct));
        await Updates(_cast.Mona).EditAsync(new StatusUpdateEditForm { StatusUpdateId = statusUpdateId, Previous = seen, Value = StatusUpdateValue.OnTrack, Title = "Week" }, Ct);
    }

    private IProjectService Projects(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IProjectService>(BrowserOf(member));

    private static string Isolated(string name) => $"{ISOLATE_START}{name}{ISOLATE_END}";

    /// <summary>Moves the clock to nine in the morning of <paramref name="day" /> in Riyadh and runs one check of the cadence job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        _cast.MoveTo(day);
        return _cast.Workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

    /// <summary>Moves the clock to <paramref name="utcTime" /> UTC on <paramref name="day" /> and runs one check of the cadence job.</summary>
    private Task CheckAtAsync(DateOnly day, TimeOnly utcTime)
    {
        _cast.Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(utcTime), TimeSpan.Zero));
        return _cast.Workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

    /// <summary>Runs <paramref name="checks" /> checks of the cadence job at once while another change holds the project's row and makes <paramref name="change" />.</summary>
    private async Task CheckWhileHeldAsync(int checks, Func<HasanaDbContext, Task> change)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR NO KEY UPDATE", Ct);
        await change(db);
        Task running = Task.WhenAll(Enumerable.Range(0, checks).Select(_ => _cast.Workspace.Server.RunCheckAsync<StatusCadenceWorker>()));
        await _cast.Workspace.Server.LetQueueAsync(checks);
        await held.CommitAsync(Ct);
        await running;
    }

    private Task SpeakArabicAsync(TestWorkspace.Member member) =>
        _cast.Workspace.Server.Api<IPersonLanguageService>(BrowserOf(member)).SaveAsync(Language.ARABIC, Ct);

    private Task<long> PostAsync(StatusUpdateValue value) =>
        Updates(_cast.Mona).PostAsync(new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = value, Title = "Week", CurrentProgress = "Going.", NextSteps = "More." }, Ct);

    /// <summary>A browser signed in as <paramref name="member" /> now, whose session the moved clock has not ended.</summary>
    private CookieContainer BrowserOf(TestWorkspace.Member member) => _cast.Workspace.Server.CreateSessionBrowser(member.Id);

    private IStatusUpdateService Updates(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IStatusUpdateService>(BrowserOf(member));

    private Task<TodayView> TodayAsync(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IMyWorkService>(BrowserOf(member)).GetTodayAsync(Ct);

    private Task<IReadOnlyList<InboxItemView>> RemindersAsync(TestWorkspace.Member member) =>
        _cast.Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.AssignedToMe, Ct);

    private Task<IReadOnlyList<InboxItemView>> ActivityAsync(TestWorkspace.Member member) =>
        _cast.Workspace.Server.Api<IInboxService>(BrowserOf(member)).GetItemsAsync(InboxQueue.Activity, Ct);

    /// <summary>How a test reopens a completed project.</summary>
    public enum Reopening
    {
        FromTheMenu,
        ByAnotherStatus,
        ByEditingTheCompletingUpdate,
        ByDeletingTheCompletingUpdate,
    }
}
