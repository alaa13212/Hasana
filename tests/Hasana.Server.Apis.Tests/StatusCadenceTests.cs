using System.Net;
using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Projects;

namespace Hasana.Server.Apis.Tests;

public sealed class StatusCadenceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly FIRST_DUE = new(2026, 12, 31);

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
        Assert.Equal((NoticeKind.StatusUpdateDue, _project), (reminder.Kind, reminder.ProjectId));
        Assert.Contains("Spring release", reminder.Text);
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
            Assert.Equal((NoticeKind.StatusLate, _project), (told.Kind, told.ProjectId));
        }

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
    public async Task With_no_owner_the_team_s_own_lead_and_Dispatchers_are_reminded_and_with_no_leaders_the_nearest_lead_above_is_told()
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

        Assert.Empty(await RemindersAsync(_mona));
        Assert.Empty(await RemindersAsync(_lina));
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

    /// <summary>Moves the clock to six in the morning of <paramref name="day" /> in Riyadh and runs one check of the cadence job.</summary>
    private Task CheckOnAsync(DateOnly day)
    {
        _workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(3, 0)), TimeSpan.Zero));
        return _workspace.Server.RunCheckAsync<StatusCadenceWorker>();
    }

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
}
