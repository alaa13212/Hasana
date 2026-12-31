using System.Net;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Reviews;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.DailyRoutines;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Daily routine a person goes through. The organisation is in Riyadh, 3 hours ahead of UTC, works Sunday to Thursday, and starts at noon on Tuesday 8 December 2026.</summary>
public sealed class DailyRoutineTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Al-Harbi", (_art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Nobody_has_the_routine_until_a_workspace_admin_turns_it_on()
    {
        Assert.Equal(DailyRoutinePhase.None, (await RoutineOf(_mona).GetAsync(Ct)).Phase);

        await ChangeSettingsAsync(form => form.IsDailyRoutineOn = true);

        DailyRoutineView routine = await RoutineOf(_mona).GetAsync(Ct);
        Assert.Equal(DailyRoutinePhase.Open, routine.Phase);
        Assert.Equal([(DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 0), (DailyRoutineStep.PlannedWork, 1), (DailyRoutineStep.TodaysUpdate, 1)], routine.Steps.Select(step => (step.Step, step.LeftCount)));
        Assert.Equal((2, 1), (routine.DoneCount, routine.MinutesLeft));
    }

    [Fact]
    public async Task Everyone_leaves_out_only_those_who_are_a_Guest_wherever_they_belong()
    {
        long print = await _workspace.CreateTeamAsync("Print");
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Omar Salem", (_art, TeamRole.Guest));
        TestWorkspace.Member newcomer = await _workspace.AddPersonAsync("Lina Haddad");
        await TurnOnAsync();
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(guest));

        await SetRoleAsync(print, (guest.Id, TeamRole.Member));

        Assert.Equal([DailyRoutinePhase.Open, DailyRoutinePhase.Open], [await PhaseAsync(guest), await PhaseAsync(newcomer)]);
    }

    [Theory]
    [InlineData(TeamRole.Lead, DailyRoutinePhase.Open)]
    [InlineData(TeamRole.Dispatcher, DailyRoutinePhase.Open)]
    [InlineData(TeamRole.Member, DailyRoutinePhase.Open)]
    [InlineData(TeamRole.Guest, DailyRoutinePhase.None)]
    public async Task Chosen_teams_give_it_to_their_leads_Dispatchers_and_members(TeamRole role, DailyRoutinePhase expected)
    {
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Salem", (_art, role));

        await TurnOnForAsync(_art);

        Assert.Equal(expected, await PhaseAsync(omar));
    }

    [Fact]
    public async Task A_sub_team_counts_only_when_chosen_itself_and_joining_or_leaving_counts_at_once()
    {
        long concept = await _workspace.CreateTeamAsync("Concept", _art);
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Salem", (concept, TeamRole.Member));
        await TurnOnForAsync(_art);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(omar));

        await SetRoleAsync(_art, (omar.Id, TeamRole.Member));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(omar));
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, omar.Id, Ct);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(omar));

        await TurnOnForAsync(_art, concept);
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(omar));
    }

    [Fact]
    public async Task Late_tasks_are_done_while_no_open_one_is_late_and_a_paused_one_is_not()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        long banner = await AddOwnAsync(TODAY.AddDays(-5));
        await AddOwnAsync(TODAY);
        Assert.Equal(2, await LeftAsync(DailyRoutineStep.LateTasks));

        await _workspace.PauseAsync(poster);
        Assert.Equal(1, await LeftAsync(DailyRoutineStep.LateTasks));
        await SetDueAsync(banner, TODAY.AddDays(3));

        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task A_step_done_is_left_again_when_new_work_comes_while_another_step_is_left()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork);
        Assert.Equal(0, await LeftAsync(DailyRoutineStep.LateTasks));

        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal(1, await LeftAsync(DailyRoutineStep.LateTasks));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = poster, Status = WorkStatus.Done }, Ct);

        Assert.Equal(0, await LeftAsync(DailyRoutineStep.LateTasks));
    }

    [Theory]
    [InlineData(-1, false, 1)]
    [InlineData(0, false, 0)]
    [InlineData(4, false, 0)]
    [InlineData(-1, true, 0)]
    [InlineData(null, false, 1)]
    public async Task Work_is_planned_by_an_open_task_due_from_today_on_or_paused(int? daysFromToday, bool isPaused, int left)
    {
        await TurnOnAsync(DailyRoutineStep.Answers, DailyRoutineStep.PlannedWork);
        await AskAsync();
        long task = await AddOwnAsync(daysFromToday is { } days ? TODAY.AddDays(days) : null);
        if (isPaused)
            await _workspace.PauseAsync(task);

        Assert.Equal(left, await LeftAsync(DailyRoutineStep.PlannedWork));
    }

    [Fact]
    public async Task Work_that_is_closed_or_someone_elses_plans_nothing()
    {
        await TurnOnAsync(DailyRoutineStep.PlannedWork);
        long closed = await AddOwnAsync(TODAY.AddDays(2));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);
        long others = await AddOwnAsync(TODAY.AddDays(2));
        await _mona.AssignAsync(others, _huda.Id);

        Assert.Equal(1, await LeftAsync(DailyRoutineStep.PlannedWork));
    }

    [Fact]
    public async Task The_Inbox_is_done_while_nothing_in_it_is_New_a_group_counts_once_and_a_snoozed_item_not()
    {
        await TurnOnAsync(DailyRoutineStep.Inbox, DailyRoutineStep.PlannedWork);
        Assert.Equal(0, await LeftAsync(DailyRoutineStep.Inbox));
        await AssignToMonaAsync();
        await AssignToMonaAsync();
        Assert.Equal(1, await LeftAsync(DailyRoutineStep.Inbox));

        IInboxService inbox = _workspace.Server.Api<IInboxService>(_mona.Browser);
        long first = (await inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct))[0].Id;
        await inbox.SnoozeAsync(new InboxRowPick(first, IsGroup: true), SnoozePeriod.ThreeHours);
        Assert.Equal(0, await LeftAsync(DailyRoutineStep.Inbox));
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(1, await LeftAsync(DailyRoutineStep.Inbox));
        await inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);

        Assert.Equal(0, await LeftAsync(DailyRoutineStep.Inbox));
    }

    [Fact]
    public async Task Answers_are_done_once_no_verdict_and_no_decision_waits_for_the_person()
    {
        await TurnOnAsync(DailyRoutineStep.Answers, DailyRoutineStep.PlannedWork);
        long reviewed = await AskAsync();
        long decided = await _huda.QuickAddAsync(_project, "Pick a colour");
        await _huda.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which?", DeciderId = _mona.Id }, Ct);
        Assert.Equal(2, await LeftAsync(DailyRoutineStep.Answers));

        await _mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = reviewed, DeliverableId = await _mona.FirstDeliverableIdAsync(reviewed), Round = 1, Verdict = Verdict.Approve }, Ct);
        Assert.Equal(1, await LeftAsync(DailyRoutineStep.Answers));
        DecisionRequestView request = Assert.Single((await _mona.Tasks.GetTaskAsync(decided, Ct)).DecisionRequests!);
        await _mona.DecisionRequests.DecideAsync(new DecideForm { TaskId = decided, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Red" }, Ct);

        Assert.Equal(0, await LeftAsync(DailyRoutineStep.Answers));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 2)]
    [InlineData(10, 4)]
    public async Task The_minutes_follow_how_many_things_are_left(int lateTasks, int minutes)
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        for (int task = 0; task < lateTasks; task++)
            await AddOwnAsync(TODAY.AddDays(-1));

        Assert.Equal(minutes, (await RoutineOf(_mona).GetAsync(Ct)).MinutesLeft);
    }

    [Fact]
    public async Task It_shows_from_the_Reminder_hour_until_midnight_on_Working_days_only()
    {
        await TurnOnAsync();
        await ChangeSettingsAsync(form => (form.ReminderHour, form.DailyRoutineDeadline) = (13, new TimeOnly(15, 0)));

        Assert.Equal((DailyRoutinePhase.None, TimeSpan.FromHours(1)), await PhaseAndWaitAsync());
        Assert.Empty(await KeptAsync());
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal((DailyRoutinePhase.Open, null), await PhaseAndWaitAsync());
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(11) - TimeSpan.FromSeconds(1));
        Assert.Equal((DailyRoutinePhase.Open, null), await PhaseAndWaitAsync());
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((DailyRoutinePhase.None, TimeSpan.FromHours(13)), await PhaseAndWaitAsync());
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(48 + 14));

        Assert.Equal((DailyRoutinePhase.None, null), await PhaseAndWaitAsync());
    }

    [Fact]
    public async Task With_nothing_left_as_it_would_first_show_there_is_none_that_day_even_once_new_work_comes()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);

        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
        await AddOwnAsync(TODAY.AddDays(-1));

        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task Once_every_step_is_done_it_stays_unsaid_until_a_screen_said_it_and_away_until_the_next_Working_day()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));

        await SetDueAsync(poster, TODAY);
        Assert.Equal([DailyRoutinePhase.FinishedUnsaid, DailyRoutinePhase.FinishedUnsaid], [await PhaseAsync(_mona), await PhaseInAnotherBrowserAsync()]);
        await RoutineOf(_mona).NoteDoneSaidAsync(Ct);
        await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal([DailyRoutinePhase.Finished, DailyRoutinePhase.Finished], [await PhaseAsync(_mona), await PhaseInAnotherBrowserAsync()]);

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        Assert.False(Assert.Single(await KeptAsync()).IsDoneSaid);
    }

    [Fact]
    public async Task Noting_that_it_was_said_does_nothing_while_a_step_is_left()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));

        await RoutineOf(_mona).NoteDoneSaidAsync(Ct);
        await SetDueAsync(poster, TODAY);

        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task Work_finished_with_no_page_open_ends_the_day_though_new_work_comes_before_the_person_returns()
    {
        await TurnOnAsync(DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.DailyRoutine, _mona.Id), signal.SignalAsync);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = poster, Status = WorkStatus.Done }, Ct);
        await CheckOpenAsync();
        await signal.WaitAsync();
        await AssignToMonaAsync();

        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task A_day_with_a_step_left_stays_open_and_one_skipped_stays_skipped()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        await AddOwnAsync(TODAY.AddDays(-1));
        long hudas = await AddAsync(_huda, TODAY.AddDays(-1));
        Assert.Equal([DailyRoutinePhase.Open, DailyRoutinePhase.Open], [await PhaseAsync(_mona), await PhaseAsync(_huda)]);
        await RoutineOf(_huda).SkipTodayAsync(Ct);
        await SetDueAsync(hudas, TODAY);

        await CheckOpenAsync();

        Assert.Equal([(_mona.Id, DailyRoutineOutcome.Open), (_huda.Id, DailyRoutineOutcome.Skipped)], (await KeptAsync()).OrderBy(day => day.Outcome).Select(day => (day.PersonId, day.Outcome)));
    }

    [Fact]
    public async Task Of_a_person_who_has_not_opened_Hasana_that_day_nothing_is_decided()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        await AddOwnAsync(TODAY.AddDays(-1));
        await CheckOpenAsync();
        Assert.Empty(await KeptAsync());
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await CheckOpenAsync();

        Assert.DoesNotContain(await KeptAsync(), day => day.Day > TODAY);
    }

    [Fact]
    public async Task Several_workers_at_once_end_a_day_once()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        await SetDueAsync(poster, TODAY);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CheckOpenAsync()));

        Assert.Equal(DailyRoutineOutcome.Finished, Assert.Single(await KeptAsync()).Outcome);
    }

    [Fact]
    public async Task Live_updates_tell_a_person_that_their_roles_changed()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.DailyRoutine, _mona.Id), signal.SignalAsync);

        await signal.HearAsync(() => SetRoleAsync(_art, (_mona.Id, TeamRole.Guest)));
        await signal.HearAsync(() => _workspace.Admin.Teams.RemoveMemberAsync(_art, _mona.Id, Ct));
    }

    [Fact]
    public async Task Skipped_it_is_gone_in_every_browser_until_the_next_Working_day_which_starts_clean()
    {
        await TurnOnAsync();
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));

        await RoutineOf(_mona).SkipTodayAsync(Ct);
        await RoutineOf(_mona).SkipTodayAsync(Ct);

        Assert.Equal([DailyRoutinePhase.None, DailyRoutinePhase.None], [await PhaseAsync(_mona), await PhaseInAnotherBrowserAsync()]);
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_workspace.Admin));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        Assert.Equal([(_mona.Id, TODAY.AddDays(1), DailyRoutineOutcome.Open)], (await KeptAsync()).Where(day => day.PersonId == _mona.Id).Select(day => (day.PersonId, day.Day, day.Outcome)));
    }

    [Fact]
    public async Task Skipping_does_nothing_before_it_begins_and_after_it_is_done()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        await ChangeSettingsAsync(form => (form.ReminderHour, form.DailyRoutineDeadline) = (13, new TimeOnly(15, 0)));
        long poster = await AddOwnAsync(TODAY.AddDays(-1));

        await RoutineOf(_mona).SkipTodayAsync(Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        await SetDueAsync(poster, TODAY);
        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
        await RoutineOf(_mona).SkipTodayAsync(Ct);

        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task Steps_changed_during_the_day_count_at_once_but_not_for_those_who_finished_or_skipped()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        TestWorkspace.Member finished = await _workspace.AddPersonToAsync("Omar Salem", (_art, TeamRole.Member));
        TestWorkspace.Member skipped = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Member));
        TestWorkspace.Member open = await _workspace.AddPersonToAsync("Sara Al-Qahtani", (_art, TeamRole.Member));
        long task = await AddAsync(finished, TODAY.AddDays(-1));
        await AddAsync(skipped, TODAY.AddDays(-1));
        await AddAsync(open, TODAY.AddDays(-1));
        foreach (TestWorkspace.Member person in new[] { finished, skipped, open })
            Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(person));
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
        await SetDueAsync(task, TODAY);
        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(finished));
        await RoutineOf(skipped).SkipTodayAsync(Ct);

        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork]);

        Assert.Equal([DailyRoutinePhase.FinishedUnsaid, DailyRoutinePhase.None, DailyRoutinePhase.Open], [await PhaseAsync(finished), await PhaseAsync(skipped), await PhaseAsync(_mona)]);
        Assert.Equal([DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork], (await RoutineOf(open).GetAsync(Ct)).Steps.Select(step => step.Step));
    }

    [Fact]
    public async Task Reads_at_once_that_find_every_step_done_all_find_it_unsaid()
    {
        await TurnOnAsync(DailyRoutineStep.LateTasks);
        long poster = await AddOwnAsync(TODAY.AddDays(-1));
        Assert.All(await PhasesAtOnceAsync(), phase => Assert.Equal(DailyRoutinePhase.Open, phase));
        await SetDueAsync(poster, TODAY);

        Assert.All(await PhasesAtOnceAsync(), phase => Assert.Equal(DailyRoutinePhase.FinishedUnsaid, phase));
        Assert.Single(await KeptAsync());
    }

    [Fact]
    public async Task What_is_kept_of_a_day_is_removed_once_the_day_is_over()
    {
        await TurnOnAsync();
        await RoutineOf(_mona).SkipTodayAsync(Ct);
        await _workspace.Server.RunCheckAsync<OldDailyRoutineWorker>();
        Assert.Single(await KeptAsync());

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(12));
        await _workspace.Server.RunCheckAsync<OldDailyRoutineWorker>();

        Assert.Empty(await KeptAsync());
    }

    [Fact]
    public async Task Live_updates_tell_only_the_person_that_their_day_ended()
    {
        await TurnOnAsync();
        ChangeSignal own = new();
        ChangeSignal others = new();
        LiveItem monas = new(LiveItemKind.DailyRoutine, _mona.Id);
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_workspace.Server.CreateSessionBrowser(_mona.Id)).WatchAsync(monas, own.SignalAsync);
        await using IAsyncDisposable refused = await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(monas, others.SignalAsync);

        await RoutineOf(_mona).SkipTodayAsync(Ct);

        await own.WaitAsync();
        await others.AssertNoneAsync();
    }

    [Fact]
    public async Task Live_updates_tell_everyone_that_the_routine_changed_for_the_organisation()
    {
        long print = await _workspace.CreateTeamAsync("Print");
        await SetRoleAsync(print, (_mona.Id, TeamRole.Member));
        await TurnOnForAsync(print);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(LiveItem.DailyRoutineSettings, signal.SignalAsync);

        await signal.HearAsync(() => ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.Inbox]));
        await signal.HearAsync(() => ChangeSettingsAsync(form => form.ReminderHour = 9));
        await signal.HearAsync(() => _workspace.Server.Api<ITeamRemovalService>(_workspace.Admin.Browser).RetireAsync(print, Ct));

        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task An_agent_has_no_tool_that_tells_of_the_routine_and_its_token_opens_no_web_API_to_it()
    {
        AgentClientCalls.Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", connected.AccessToken);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);

        Assert.DoesNotContain(tools, tool => (tool.Name + tool.Description).Contains("routine", StringComparison.OrdinalIgnoreCase));
        foreach (string method in new[] { "Get", "SkipToday", "NoteDoneSaid" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync($"/api/app/DailyRoutineService/{method}", new { }, Ct)).StatusCode);
    }

    private IDailyRoutineService RoutineOf(TestWorkspace.Member member) => _workspace.Server.Api<IDailyRoutineService>(member.Browser);

    private async Task<DailyRoutinePhase> PhaseAsync(TestWorkspace.Member member) => (await RoutineOf(member).GetAsync(Ct)).Phase;

    private async Task<DailyRoutinePhase> PhaseInAnotherBrowserAsync() =>
        (await _workspace.Server.Api<IDailyRoutineService>(_workspace.Server.CreateSessionBrowser(_mona.Id)).GetAsync(Ct)).Phase;

    private Task<DailyRoutinePhase[]> PhasesAtOnceAsync() => Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PhaseAsync(_mona)));

    private async Task<(DailyRoutinePhase Phase, TimeSpan? BeginsIn)> PhaseAndWaitAsync()
    {
        DailyRoutineView routine = await RoutineOf(_mona).GetAsync(Ct);
        return (routine.Phase, routine.BeginsIn);
    }

    /// <summary>How many things Mona's open routine says are left in <paramref name="step" />.</summary>
    private async Task<int> LeftAsync(DailyRoutineStep step) => (await RoutineOf(_mona).GetAsync(Ct)).Steps.Single(item => item.Step == step).LeftCount;

    private Task CheckOpenAsync() => _workspace.Server.RunCheckAsync<OpenDailyRoutineWorker>();

    /// <summary>Every day kept of anyone's routine.</summary>
    private async Task<IReadOnlyList<DailyRoutineDay>> KeptAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.DailyRoutineDays.AsNoTracking().ToListAsync(Ct);
    }

    private Task<long> AddOwnAsync(DateOnly? due) => AddAsync(_mona, due);

    /// <summary>Adds a task that <paramref name="member" /> assigns to themselves, due on <paramref name="due" />.</summary>
    private async Task<long> AddAsync(TestWorkspace.Member member, DateOnly? due)
    {
        long task = await member.QuickAddOwnAsync(_project, "Poster");
        if (due is { } date)
            await SetDueAsync(task, date);
        return task;
    }

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }

    private async Task AssignToMonaAsync() => await _huda.AssignAsync(await _huda.QuickAddAsync(_project, "Flyer"), _mona.Id);

    /// <summary>Adds a task that waits for Mona's verdict.</summary>
    private async Task<long> AskAsync()
    {
        long task = await _huda.QuickAddOwnAsync(_project, "Sketch");
        await _huda.RequestApprovalAsync(task, _mona);
        return task;
    }

    private Task SetRoleAsync(long teamId, (long PersonId, TeamRole Role) seat) =>
        _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = teamId, PersonId = seat.PersonId, Role = seat.Role }, Ct);

    /// <summary>Turns the routine on for everyone, with <paramref name="steps" /> when any are given.</summary>
    private Task TurnOnAsync(params DailyRoutineStep[] steps) => ChangeSettingsAsync(form =>
    {
        form.IsDailyRoutineOn = true;
        if (steps.Length > 0)
            form.DailyRoutineSteps = steps;
    });

    private Task TurnOnForAsync(params long[] teamIds) =>
        ChangeSettingsAsync(form => (form.IsDailyRoutineOn, form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (true, DailyRoutineAudience.ChosenTeams, teamIds));

    private async Task ChangeSettingsAsync(Action<OrganisationSettingsForm> change)
    {
        IOrganisationSettingsService settings = _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        change(form);
        await settings.ChangeAsync(form, Ct);
    }
}
