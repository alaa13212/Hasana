using System.Net;
using System.Text.Json;
using Hasana.Application.DailyRoutines;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.DailyRoutines;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a person writes that they do today. The organisation is in Riyadh, works Sunday to Thursday, and starts at noon on Tuesday 8 December 2026.</summary>
public sealed class TodaysUpdateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string TEXT = "  Finish the zeppelin poster\n\nمراجعة الشعار مع هدى\n";

    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Al-Harbi", (art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", art);
        await ChangeSettingsAsync(form => (form.IsDailyRoutineOn, form.DailyRoutineSteps) = (true, [DailyRoutineStep.TodaysUpdate]));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task It_begins_from_the_open_tasks_of_the_person_that_are_due_today_and_no_others()
    {
        Assert.Equal(string.Empty, (await ReadAsync(_mona)).Text);
        await AddAsync(_mona, ("Poster", TODAY));
        await AddAsync(_mona, ("شعار الحملة", TODAY));
        await AddAsync(_mona, ("Late", TODAY.AddDays(-1)));
        await AddAsync(_mona, ("Tomorrow", TODAY.AddDays(1)));
        await AddAsync(_mona, ("Undated", null));
        await AddAsync(_huda, ("Someone else's", TODAY));
        await _workspace.PauseAsync(await AddAsync(_mona, ("Paused", TODAY)));
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await AddAsync(_mona, ("Closed", TODAY)), Status = WorkStatus.Done }, Ct);

        TodaysUpdateView update = await ReadAsync(_mona);

        Assert.Equal(new TodaysUpdateView(TODAY, TodaysUpdatePhase.ToWrite, "Poster\nشعار الحملة"), update);
    }

    [Fact]
    public async Task Saving_keeps_the_text_exactly_for_every_device_and_completes_the_step_for_the_day()
    {
        await AddAsync(_mona, ("Poster", TODAY));
        DailyRoutineStepView step = Assert.Single((await RoutineOf(_mona).GetAsync(Ct)).Steps);
        Assert.Equal((DailyRoutineStep.TodaysUpdate, 1), (step.Step, step.LeftCount));

        await SaveAsync(_mona, TEXT);

        TodaysUpdateView elsewhere = await _workspace.Server.Api<ITodaysUpdateService>(_workspace.Server.CreateSessionBrowser(_mona.Id)).GetAsync(Ct);
        Assert.Equal(new TodaysUpdateView(TODAY, TodaysUpdatePhase.Saved, TEXT), elsewhere);
        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
        await AddAsync(_mona, ("Another", TODAY));
        await SaveAsync(_mona, "Changed");
        Assert.Equal((TodaysUpdatePhase.Saved, "Changed"), await PhaseAndTextAsync(_mona));
        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync(_mona));
    }

    [Fact]
    public async Task The_step_stays_done_beside_one_that_is_left_also_once_the_text_is_changed()
    {
        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate]);
        await SaveAsync(_mona, "One");
        await SaveAsync(_mona, "Two");

        Assert.Equal([(DailyRoutineStep.PlannedWork, 1), (DailyRoutineStep.TodaysUpdate, 0)], (await RoutineOf(_mona).GetAsync(Ct)).Steps.Select(step => (step.Step, step.LeftCount)));
    }

    [Fact]
    public async Task A_text_that_is_empty_or_too_long_is_refused_and_completes_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.EmptyTodaysUpdate, () => SaveAsync(_mona, " \n "));
        await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateTooLong, () => SaveAsync(_mona, new string('a', TodaysUpdate.MAX_LENGTH + 1)));

        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync(_mona));
        Assert.Empty(await KeptAsync());
    }

    [Fact]
    public async Task It_can_be_written_from_the_Reminder_hour_until_the_day_ends_on_Working_days_only()
    {
        await ChangeSettingsAsync(form => (form.ReminderHour, form.DailyRoutineDeadline) = (13, new TimeOnly(15, 0)));
        Assert.Equal(TodaysUpdateView.None(TODAY, TimeSpan.FromHours(1)), await ReadAsync(_mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateClosed, () => SaveAsync(_mona, TEXT));

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(12) - TimeSpan.FromSeconds(1));
        Assert.Equal(TodaysUpdatePhase.ToWrite, (await ReadAsync(_mona)).Phase);
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1) + TimeSpan.FromHours(48 + 14));

        Assert.Equal(TodaysUpdateView.None(TODAY.AddDays(3)), await ReadAsync(_mona));
    }

    [Fact]
    public async Task On_the_next_day_the_text_is_read_nowhere_and_is_deleted()
    {
        await SaveAsync(_mona, TEXT);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(12) - TimeSpan.FromSeconds(1));
        await _workspace.Server.RunCheckAsync<OldDailyRoutineWorker>();
        Assert.Equal((TodaysUpdatePhase.Saved, TEXT), await PhaseAndTextAsync(_mona));

        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((TodaysUpdatePhase.None, string.Empty), await PhaseAndTextAsync(_mona));
        await _workspace.Server.RunCheckAsync<OldDailyRoutineWorker>();
        Assert.Empty(await KeptAsync());
    }

    [Fact]
    public async Task The_next_day_starts_anew_and_takes_no_text_of_the_day_before()
    {
        await SaveAsync(_mona, TEXT);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal(new TodaysUpdateView(TODAY.AddDays(1), TodaysUpdatePhase.ToWrite), await ReadAsync(_mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateClosed, () => UpdateOf(_mona).SaveAsync(new TodaysUpdateForm { Day = TODAY, Text = TEXT }, Ct));
        await UpdateOf(_mona).SaveAsync(new TodaysUpdateForm { Day = TODAY.AddDays(1), Text = "Wednesday" }, Ct);

        TodaysUpdate kept = Assert.Single(await KeptAsync());
        Assert.Equal((TODAY.AddDays(1), "Wednesday"), (kept.Day, kept.Text));
    }

    [Fact]
    public async Task Once_the_routine_is_finished_it_can_still_be_written_when_its_step_is_added()
    {
        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.LateTasks]);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
        Assert.Equal(TodaysUpdateView.None(TODAY), await ReadAsync(_mona));

        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.LateTasks, DailyRoutineStep.TodaysUpdate]);
        await SaveAsync(_mona, TEXT);

        Assert.Equal((TodaysUpdatePhase.Saved, TEXT), await PhaseAndTextAsync(_mona));
    }

    [Fact]
    public async Task After_Skip_today_there_is_nothing_to_write_unless_a_text_was_saved()
    {
        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate]);
        await SaveAsync(_mona, TEXT);
        await RoutineOf(_mona).SkipTodayAsync(Ct);
        await RoutineOf(_huda).SkipTodayAsync(Ct);

        Assert.Equal(TodaysUpdateView.Skipped(TODAY), await ReadAsync(_huda));
        await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateClosed, () => SaveAsync(_huda, TEXT));
        await SaveAsync(_mona, "Changed");
        Assert.Equal((TodaysUpdatePhase.Saved, "Changed"), await PhaseAndTextAsync(_mona));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_the_step_or_the_routine_turned_off_a_saved_text_can_only_be_read_and_none_be_written(bool isRoutineOn)
    {
        await SaveAsync(_mona, TEXT);

        await ChangeSettingsAsync(form => (form.IsDailyRoutineOn, form.DailyRoutineSteps) = (isRoutineOn, isRoutineOn ? [DailyRoutineStep.Inbox] : form.DailyRoutineSteps));

        Assert.Equal((TodaysUpdatePhase.ReadOnly, TEXT), await PhaseAndTextAsync(_mona));
        Assert.Equal(TodaysUpdateView.None(TODAY), await ReadAsync(_huda));
        foreach (TestWorkspace.Member person in new[] { _mona, _huda })
            await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateClosed, () => SaveAsync(person, "New"));
        Assert.Equal((TodaysUpdatePhase.ReadOnly, TEXT), await PhaseAndTextAsync(_mona));
    }

    [Fact]
    public async Task Saves_at_once_leave_one_text()
    {
        string[] texts = ["One", "Two", "Three", "Four"];

        bool[] accepted = await Task.WhenAll(texts.Select(text => IsAcceptedAsync(Refusal.TodaysUpdateSavedMeanwhile, SaveOverAsync(text, null))));

        Assert.Equal(texts[Assert.Single(Enumerable.Range(0, texts.Length), place => accepted[place])], Assert.Single(await KeptAsync()).Text);
    }

    [Fact]
    public async Task A_text_replaces_only_the_saved_one_the_person_saw()
    {
        await SaveOverAsync("Phone", null);
        await TestWorkspace.AssertRefusedAsync(Refusal.TodaysUpdateSavedMeanwhile, () => SaveOverAsync("Laptop", null));
        Assert.Equal((TodaysUpdatePhase.Saved, "Phone"), await PhaseAndTextAsync(_mona));

        await SaveOverAsync("Phone", null);
        await SaveOverAsync("Laptop", "Phone");
        Assert.Equal((TodaysUpdatePhase.Saved, "Laptop"), await PhaseAndTextAsync(_mona));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_at_once_with_Skip_today_is_kept_whole_or_refused(bool isSaveFirst)
    {
        await ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate]);

        bool isSaved = await IsSavedBesideAsync(() => RoutineOf(_mona).SkipTodayAsync(Ct), isSaveFirst);

        Assert.Equal(isSaved ? new TodaysUpdateView(TODAY, TodaysUpdatePhase.Saved, TEXT) : TodaysUpdateView.Skipped(TODAY), await ReadAsync(_mona));
        Assert.Equal(isSaved ? 1 : 0, (await KeptAsync()).Count);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync(_mona));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_at_once_with_turning_the_step_off_is_kept_whole_or_refused(bool isSaveFirst)
    {
        bool isSaved = await IsSavedBesideAsync(() => ChangeSettingsAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.Inbox]), isSaveFirst);

        Assert.Equal(isSaved ? new TodaysUpdateView(TODAY, TodaysUpdatePhase.ReadOnly, TEXT) : TodaysUpdateView.None(TODAY), await ReadAsync(_mona));
        Assert.Equal(isSaved ? 1 : 0, (await KeptAsync()).Count);
    }

    [Fact]
    public async Task A_saved_text_tells_when_it_can_be_changed_again_once_the_Reminder_hour_moved_later()
    {
        await SaveAsync(_mona, TEXT);

        await ChangeSettingsAsync(form => (form.ReminderHour, form.DailyRoutineDeadline) = (13, new TimeOnly(15, 0)));
        Assert.Equal(new TodaysUpdateView(TODAY, TodaysUpdatePhase.ReadOnly, TEXT, TimeSpan.FromHours(1)), await ReadAsync(_mona));

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal((TodaysUpdatePhase.Saved, TEXT), await PhaseAndTextAsync(_mona));
    }

    [Fact]
    public async Task Nobody_else_reads_it_by_the_same_call_or_by_search()
    {
        await SaveAsync(_mona, TEXT);

        foreach (TestWorkspace.Member other in new[] { _huda, _workspace.Admin })
        {
            Assert.Equal((TodaysUpdatePhase.ToWrite, string.Empty), await PhaseAndTextAsync(other));
            string found = JsonSerializer.Serialize(await _workspace.Server.Api<ISearchService>(other.Browser).SearchAsync(new SearchForm { Text = "zeppelin" }, Ct));
            Assert.DoesNotContain("Finish the zeppelin", found, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Live_updates_tell_only_the_person_that_it_was_saved()
    {
        ChangeSignal own = new();
        ChangeSignal others = new();
        LiveItem monas = new(LiveItemKind.DailyRoutine, _mona.Id);
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_workspace.Server.CreateSessionBrowser(_mona.Id)).WatchAsync(monas, own.SignalAsync);
        await using IAsyncDisposable refused = await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(monas, others.SignalAsync);

        await SaveAsync(_mona, TEXT);

        await own.WaitAsync();
        await others.AssertNoneAsync();
    }

    [Fact]
    public async Task An_agent_has_no_tool_that_tells_of_it_and_its_token_opens_no_web_API_to_it()
    {
        AgentClientCalls.Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", connected.AccessToken);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);

        Assert.DoesNotContain(tools, tool => (tool.Name + tool.Description).Contains("today's update", StringComparison.OrdinalIgnoreCase));
        foreach (string method in new[] { "Get", "Save" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync($"/api/app/TodaysUpdateService/{method}", new { }, Ct)).StatusCode);
    }

    private IDailyRoutineService RoutineOf(TestWorkspace.Member member) => _workspace.Server.Api<IDailyRoutineService>(member.Browser);

    private async Task<DailyRoutinePhase> PhaseAsync(TestWorkspace.Member member) => (await RoutineOf(member).GetAsync(Ct)).Phase;

    private ITodaysUpdateService UpdateOf(TestWorkspace.Member member) => _workspace.Server.Api<ITodaysUpdateService>(member.Browser);

    private Task<TodaysUpdateView> ReadAsync(TestWorkspace.Member member) => UpdateOf(member).GetAsync(Ct);

    private async Task<(TodaysUpdatePhase Phase, string Text)> PhaseAndTextAsync(TestWorkspace.Member member)
    {
        TodaysUpdateView update = await ReadAsync(member);
        return (update.Phase, update.Text);
    }

    /// <summary>Saves <paramref name="text" /> over what is saved now.</summary>
    private async Task SaveAsync(TestWorkspace.Member member, string text) => await UpdateOf(member).SaveAsync(new TodaysUpdateForm { Day = TODAY, Text = text, Over = (await ReadAsync(member)).SavedText }, Ct);

    /// <summary>Has Mona save <paramref name="text" /> having last seen <paramref name="over" /> saved.</summary>
    private Task SaveOverAsync(string text, string? over) => UpdateOf(_mona).SaveAsync(new TodaysUpdateForm { Day = TODAY, Text = text, Over = over }, Ct);

    /// <summary>Saves <see cref="TEXT" /> at the same moment as <paramref name="change" /> is made; whether it was accepted.</summary>
    private async Task<bool> IsSavedBesideAsync(Func<Task> change, bool isSaveFirst)
    {
        Task? changing = isSaveFirst ? null : change();
        Task<bool> saving = IsAcceptedAsync(Refusal.TodaysUpdateClosed, SaveOverAsync(TEXT, null));
        await (changing ?? change());
        return await saving;
    }

    /// <summary>Whether <paramref name="saving" /> is accepted, when it is not refused for <paramref name="reason" />.</summary>
    private static async Task<bool> IsAcceptedAsync(Refusal reason, Task saving)
    {
        try
        {
            await saving;
            return true;
        }
        catch (RefusedException refused) when (refused.Reason == reason)
        {
            return false;
        }
    }

    /// <summary>Every update kept of anyone.</summary>
    private async Task<IReadOnlyList<TodaysUpdate>> KeptAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.TodaysUpdates.AsNoTracking().ToListAsync(Ct);
    }

    /// <summary>Adds the task <paramref name="added" /> names that <paramref name="member" /> assigns to themselves, due on its day.</summary>
    private async Task<long> AddAsync(TestWorkspace.Member member, (string Name, DateOnly? Due) added)
    {
        long taskId = await member.QuickAddOwnAsync(_project, added.Name);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, added.Due), Ct);
        return taskId;
    }

    private async Task ChangeSettingsAsync(Action<OrganisationSettingsForm> change)
    {
        IOrganisationSettingsService settings = _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        change(form);
        await settings.ChangeAsync(form, Ct);
    }
}
