using System.Globalization;
using System.Net;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Localisation;
using Hasana.Application.People;
using Hasana.Application.Push;
using Hasana.Application.Slack;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.DailyRoutines;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The one reminder of the Daily routine on Huda's phone and in her Slack. It is noon on Tuesday 8 December 2026 in Riyadh as each test starts; the reminder is at 12:30 and the deadline at 13:00.</summary>
public sealed class DailyRoutineReminderTests(PostgresContainer postgres) : SlackTestsBase(postgres)
{
    private const string PLAN = "Left in your Daily routine before 13:00: plan work for today or later";

    private static readonly DateOnly TODAY = new(2026, 12, 8);
    private static readonly TimeSpan HALF_HOUR = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan DAY = TimeSpan.FromDays(1);

    private IReadOnlyList<string> Titles => Service.MessagesOf(Phone).Select(message => Of(message, "title")).ToList();

    [Fact]
    public async Task At_its_time_it_goes_once_to_the_device_and_once_to_Slack()
    {
        await StartAsync();
        await CheckAfterAsync(HALF_HOUR - SECOND);
        Assert.Empty(Titles);

        await CheckAfterAsync(SECOND);
        await CheckAfterAsync(MINUTE);
        await CheckAfterAsync(TimeSpan.FromHours(3));

        Assert.Equal([PLAN], Titles);
        Assert.StartsWith(PLAN, Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Left in your Daily routine before 13:00: look at the Inbox, plan work for today or later", "1 new item in your Inbox")]
    [InlineData("ar", "بقي في روتينك اليومي قبل 13:00: مراجعة الوارد، التخطيط لعمل اليوم أو ما بعده", "عنصر جديد في الوارد")]
    public async Task It_names_the_steps_left_and_how_many_are_New_and_nothing_else_and_opens_the_first_step(string code, string steps, string news)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(code)!, Ct);
        await StartAsync();
        await AssignAndSendAsync();
        IReadOnlyList<int> before = await InboxAsync();

        await CheckAfterAsync(HALF_HOUR - MINUTE);

        Assert.Equal((steps, news, "/inbox", code), Service.MessagesOf(Phone).Select(message => (Of(message, "title"), Of(message, "body"), Of(message, "url"), Of(message, "lang"))).Last());
        string text = TextsToHuda()[^1];
        Assert.StartsWith($"{steps}\n", text, StringComparison.Ordinal);
        Assert.Contains(news, text, StringComparison.Ordinal);
        Assert.Contains("<https://hasana.example/inbox|", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Sketch the hero", text, StringComparison.Ordinal);
        Assert.Equal(before, await InboxAsync());
    }

    [Fact]
    public async Task With_only_Todays_update_left_it_opens_the_box_on_Home()
    {
        await StartAsync(DailyRoutineStep.LateTasks, DailyRoutineStep.TodaysUpdate);

        await CheckAfterAsync(HALF_HOUR);

        Assert.Equal(("Left in your Daily routine before 13:00: write what you will do today", "/#todays-update"), Service.MessagesOf(Phone).Select(message => (Of(message, "title"), Of(message, "url"))).Single());
        Assert.Contains("<https://hasana.example/#todays-update|", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_left_as_it_is_sent_counts()
    {
        await StartAsync();
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        Slack.Status = HttpStatusCode.ServiceUnavailable;
        await CheckAfterAsync(HALF_HOUR);
        await AddLateTaskAsync();
        Service.Refusal = null;
        Slack.Status = null;

        await CheckAfterAsync(MINUTE);

        Assert.Equal(["Left in your Daily routine before 13:00: deal with late tasks, plan work for today or later"], Titles);
        Assert.Single(TextsToHuda());
    }

    [Theory]
    [InlineData("finished")]
    [InlineData("skipped")]
    [InlineData("nothing left from the start")]
    [InlineData("deactivated")]
    [InlineData("not chosen")]
    [InlineData("guest")]
    [InlineData("turned off")]
    [InlineData("no reminder")]
    [InlineData("skip date")]
    public async Task It_does_not_go_to_someone_with_nothing_to_be_reminded_of(string why)
    {
        await StartAsync();
        await SettleBeforeAsync(why);

        await CheckAfterAsync(HALF_HOUR);
        await CheckAfterAsync(MINUTE);

        Assert.Empty(Titles);
        Assert.Empty(TextsToHuda());
    }

    [Theory]
    [InlineData("skipped")]
    [InlineData("deactivated")]
    [InlineData("turned off")]
    [InlineData("no reminder")]
    [InlineData("skip date")]
    public async Task One_that_waits_to_be_tried_again_is_dropped_once_there_is_nothing_to_remind_of(string why)
    {
        await StartAsync();
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        Slack.Status = HttpStatusCode.ServiceUnavailable;
        await CheckAfterAsync(HALF_HOUR);
        await SettleBeforeAsync(why);
        Service.Refusal = null;
        Slack.Status = null;

        await CheckAfterAsync(TimeSpan.FromMinutes(5));

        Assert.Empty(Titles);
        Assert.Empty(TextsToHuda());
        await AssertNothingWaitsAsync();
    }

    [Fact]
    public async Task It_goes_on_Working_days_only()
    {
        await StartAsync();
        await CheckAfterAsync(HALF_HOUR);
        await CheckAfterAsync(DAY);
        await CheckAfterAsync(DAY);
        Assert.Equal(3, TextsToHuda().Count);

        await CheckAfterAsync(DAY);
        await CheckAfterAsync(DAY);
        Assert.Equal(3, TextsToHuda().Count);
        await CheckAfterAsync(DAY);

        Assert.Equal(4, TextsToHuda().Count);
    }

    [Fact]
    public async Task A_Skip_date_has_no_ring_and_the_next_Working_day_has_one_with_its_reminder()
    {
        await StartAsync();
        await ChangeSettingsAsync(form => form.DailyRoutineSkipDates = [TODAY]);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync());

        await CheckAfterAsync(HALF_HOUR);
        Assert.Empty(Titles);
        await CheckAfterAsync(DAY);

        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync());
        Assert.Single(Titles);
    }

    [Fact]
    public async Task Several_workers_at_once_send_it_once()
    {
        await StartAsync();
        Workspace.Server.Clock.Advance(HALF_HOUR);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Server.RunCheckAsync<DailyRoutineReminderWorker>()));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Server.SendDueNoticesAsync()));

        Assert.Single(Titles);
        Assert.Single(TextsToHuda());
    }

    [Theory]
    [InlineData(59, 1)]
    [InlineData(60, 0)]
    public async Task A_server_that_was_down_at_its_time_still_sends_it_until_the_deadline(int minutes, int messages)
    {
        await StartAsync();

        await CheckAfterAsync(TimeSpan.FromMinutes(minutes));

        Assert.Equal(messages, Titles.Count);
        Assert.Equal(messages, TextsToHuda().Count);
    }

    [Fact]
    public async Task One_that_could_not_be_sent_before_the_deadline_never_goes()
    {
        await StartAsync();
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        Slack.Status = HttpStatusCode.ServiceUnavailable;
        for (int minute = 0; minute < 59; minute++)
            await CheckAfterAsync(MINUTE);

        Service.Refusal = null;
        Slack.Status = null;
        int asked = Service.Asked;
        Assert.True(asked > 1);
        for (int minute = 0; minute < 30; minute++)
            await CheckAfterAsync(MINUTE);

        Assert.Equal(asked, Service.Asked);
        Assert.Empty(TextsToHuda());
        await AssertNothingWaitsAsync();
    }

    [Fact]
    public async Task The_push_service_is_told_to_keep_it_no_longer_than_until_the_deadline()
    {
        await StartAsync();

        await CheckAfterAsync(HALF_HOUR + MINUTE);

        Assert.Equal([TimeSpan.FromMinutes(29)], Service.Lifetimes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_channel_turned_off_for_everyone_carries_none_and_the_other_does(bool isPushOff)
    {
        await StartAsync();
        await ChangeSettingsAsync(form => (form.IsPushOn, form.IsSlackOn) = (!isPushOff, isPushOff));

        await CheckAfterAsync(HALF_HOUR);

        Assert.Equal((isPushOff ? 0 : 1, isPushOff ? 1 : 0), (Titles.Count, TextsToHuda().Count));
    }

    [Fact]
    public async Task Slack_that_was_disconnected_carries_none()
    {
        await StartAsync();
        await Connection.DisconnectAsync(Ct);

        await CheckAfterAsync(HALF_HOUR);

        Assert.Single(Titles);
        Assert.Empty(TextsToHuda());
    }

    [Fact]
    public async Task Times_changed_after_it_went_send_no_second_one_that_day()
    {
        await StartAsync();
        await CheckAfterAsync(HALF_HOUR);

        await ChangeSettingsAsync(form => form.DailyRoutineDeadline = new TimeOnly(15, 0));
        await CheckAfterAsync(TimeSpan.FromHours(2));
        Assert.Single(Titles);
        await CheckAfterAsync(DAY);

        Assert.Equal(2, Titles.Count);
        Assert.Equal(2, TextsToHuda().Count);
    }

    [Fact]
    public async Task Turned_on_after_its_time_it_first_goes_on_the_next_Working_day()
    {
        await ConnectAsync();
        Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(45));
        await ChangeSettingsAsync(form => form.IsDailyRoutineOn = true);

        await CheckAfterAsync(MINUTE);
        Assert.Empty(Titles);
        await CheckAfterAsync(DAY);

        Assert.Single(Titles);
    }

    [Fact]
    public async Task Times_changed_so_that_its_time_has_passed_leave_the_day_without_one()
    {
        await StartAsync();
        await ChangeSettingsAsync(form => form.DailyRoutineReminder = DailyRoutineReminder.Hour);

        await CheckAfterAsync(MINUTE);
        await CheckAfterAsync(HALF_HOUR);
        Assert.Empty(Titles);
        await CheckAfterAsync(DAY);

        Assert.Single(Titles);
    }

    [Fact]
    public async Task Its_time_moved_later_before_it_went_is_followed()
    {
        await StartAsync();
        await ChangeSettingsAsync(form => (form.DailyRoutineDeadline, form.DailyRoutineReminder) = (new TimeOnly(16, 30), DailyRoutineReminder.QuarterHour));

        await CheckAfterAsync(TimeSpan.FromHours(4));
        Assert.Empty(Titles);
        await CheckAfterAsync(TimeSpan.FromMinutes(15));

        Assert.Equal(["Left in your Daily routine before 16:30: plan work for today or later"], Titles);
    }

    [Fact]
    public async Task Its_time_is_in_the_organisations_time_zone()
    {
        await StartAsync();
        await ChangeSettingsAsync(form => form.TimeZone = "Pacific/Auckland");

        await CheckAfterAsync(TimeSpan.FromHours(14.5) - SECOND);
        Assert.Empty(Titles);
        await CheckAfterAsync(SECOND);

        Assert.Equal([PLAN], Titles);
    }

    [Fact]
    public async Task After_the_deadline_the_routine_stays_open_and_can_be_finished()
    {
        await StartAsync(DailyRoutineStep.LateTasks);
        long late = await AddLateTaskAsync();
        await CheckAfterAsync(TimeSpan.FromHours(2));
        DailyRoutineView routine = await RoutineOfHuda().GetAsync(Ct);
        Assert.Equal((DailyRoutinePhase.Open, TimeSpan.FromHours(-1)), (routine.Phase, routine.Deadline!.Left));

        await SetDueAsync(late, TODAY);

        Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync());
        await CheckAfterAsync(MINUTE);
        Assert.Empty(Titles);
    }

    [Fact]
    public async Task The_deadline_and_from_when_to_warn_come_with_the_open_routine()
    {
        await StartAsync();
        Assert.Equal(new DailyRoutineDeadline(new TimeOnly(13, 0), TimeSpan.FromHours(1), HALF_HOUR), (await RoutineOfHuda().GetAsync(Ct)).Deadline);

        await ChangeSettingsAsync(form => form.DailyRoutineReminder = DailyRoutineReminder.None);

        Assert.Equal(new DailyRoutineDeadline(new TimeOnly(13, 0), TimeSpan.FromHours(1), null), (await RoutineOfHuda().GetAsync(Ct)).Deadline);
    }

    [Fact]
    public async Task A_notice_on_its_way_at_the_same_time_goes_by_itself()
    {
        await StartAsync();
        Workspace.Server.Clock.Advance(HALF_HOUR);
        await Mona.AssignAsync(TaskId, Huda.Id);

        await CheckAfterAsync(TimeSpan.Zero);
        await CheckAfterAsync(MINUTE);

        Assert.Equal(2, Titles.Count);
        Assert.Equal(2, TextsToHuda().Count);
        Assert.Single(Titles, title => title.Contains("Sketch the hero", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_Inbox_item_deleted_with_its_task_takes_its_waiting_messages_along()
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal(2, await db.NoticeDeliveries.CountAsync(Ct));

        await db.InboxItems.ExecuteDeleteAsync(Ct);

        await AssertNothingWaitsAsync();
    }

    [Fact]
    public async Task Someone_whose_check_fails_is_tried_again_and_nobody_else_is_reminded_of_work_that_came_later()
    {
        using FakePushDevice monasPhone = new();
        await PushOf(Mona).TurnOnAsync(monasPhone.Form, Ct);
        await StartAsync();
        await PlanAsync(Mona);
        await ExecuteAsync("CREATE FUNCTION refuse_day() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'refused'; END $$");
        await ExecuteAsync($"CREATE TRIGGER refuse_day BEFORE INSERT ON daily_routine_days FOR EACH ROW WHEN (NEW.person_id = {Huda.Id}) EXECUTE FUNCTION refuse_day()");
        await CheckAfterAsync(HALF_HOUR);

        await AddLateTaskAsync(Mona);
        await CheckAfterAsync(MINUTE);
        Assert.Empty(Titles);
        await ExecuteAsync("DROP FUNCTION refuse_day CASCADE");
        await CheckAfterAsync(MINUTE);
        await CheckAfterAsync(MINUTE);

        Assert.Equal([PLAN], Titles);
        Assert.Single(TextsToHuda());
        Assert.Empty(Service.MessagesOf(monasPhone));
    }

    [Fact]
    public async Task Each_of_a_persons_devices_gets_one()
    {
        using FakePushDevice laptop = new();
        await Workspace.Server.Api<IPushDeviceService>(Workspace.Server.CreateSessionBrowser(Huda.Id)).TurnOnAsync(laptop.Form, Ct);
        await StartAsync();

        await CheckAfterAsync(HALF_HOUR);
        await CheckAfterAsync(MINUTE);

        Assert.Equal([PLAN], Titles);
        Assert.Equal([PLAN], Service.MessagesOf(laptop).Select(message => Of(message, "title")));
    }

    [Fact]
    public async Task What_a_person_chose_to_be_sent_does_not_stop_it()
    {
        await StartAsync();
        foreach (NoticeTopic topic in Enum.GetValues<NoticeTopic>())
        {
            await ChooseAsync(topic, false);
            await ChooseInSlackAsync(topic, false);
        }

        await CheckAfterAsync(HALF_HOUR);

        Assert.Equal([PLAN], Titles);
        Assert.Single(TextsToHuda());
    }

    [Fact]
    public async Task A_Slack_link_that_Slack_refuses_does_not_stop_the_one_to_the_device()
    {
        await StartAsync();
        (Slack.Error, Slack.RefusedAccount) = ("user_disabled", HUDAS_ACCOUNT);
        await CheckAfterAsync(HALF_HOUR);
        Assert.Equal(SlackLinkState.Refused, (await LinkOf(Huda).GetAsync(Ct)).State);
        Slack.Error = null;

        await CheckAfterAsync(DAY);

        Assert.Equal(2, Titles.Count(title => title.StartsWith("Left in your Daily routine", StringComparison.Ordinal)));
        Assert.Empty(TextsToHuda());
    }

    [Fact]
    public async Task A_Skip_date_stays_a_Working_day_for_everything_else()
    {
        await StartAsync();
        await ChangeSettingsAsync(form => form.DailyRoutineSkipDates = [TODAY.AddDays(1)]);
        long task = await Huda.QuickAddOwnAsync(ProjectId, "Poster");
        await SetDueAsync(task, TODAY);
        await Huda.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.WorkingDays }, Ct);

        await Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal(TODAY.AddDays(1), await db.Tasks.Where(next => next.Name == "Poster" && next.ClosedAt == null).Select(next => next.DueDate).SingleAsync(Ct));
    }

    [Theory]
    [InlineData("2027-03-28T11:30:00Z")]
    [InlineData("2027-10-31T12:30:00Z")]
    public async Task On_the_day_the_clocks_change_it_goes_at_its_time_by_the_new_clock(string at)
    {
        await StartAsync();
        await ChangeSettingsAsync(form => form.TimeZone = "Europe/London");
        TimeSpan until = DateTimeOffset.Parse(at, CultureInfo.InvariantCulture) - Workspace.Server.Clock.GetUtcNow();

        await CheckAfterAsync(until - SECOND);
        Assert.Empty(TextsToHuda());
        await CheckAfterAsync(SECOND);

        Assert.StartsWith(PLAN, Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    /// <summary>Turns the routine on for everyone, with <paramref name="steps" /> or else every step it has at first but Today's update, for Huda with a phone and Slack.</summary>
    private async Task StartAsync(params DailyRoutineStep[] steps)
    {
        await ConnectAsync();
        await ChangeSettingsAsync(form =>
        {
            form.IsDailyRoutineOn = true;
            form.DailyRoutineSteps = steps.Length > 0 ? steps : [DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork];
        });
    }

    /// <summary>Lets <paramref name="time" /> go by, then looks for reminders and sends what is due.</summary>
    private async Task CheckAfterAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await Workspace.Server.RunCheckAsync<DailyRoutineReminderWorker>();
        await Workspace.Server.SendDueNoticesAsync();
    }

    /// <summary>Has Huda's day come to have nothing to be reminded of, as <paramref name="why" /> says.</summary>
    private async Task SettleBeforeAsync(string why)
    {
        switch (why)
        {
            case "finished":
                Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync());
                await PlanAsync();
                Assert.Equal(DailyRoutinePhase.FinishedUnsaid, await PhaseAsync());
                await AddLateTaskAsync();
                break;
            case "skipped":
                await RoutineOfHuda().SkipTodayAsync(Ct);
                break;
            case "nothing left from the start":
                await PlanAsync();
                break;
            case "deactivated":
                await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
                break;
            case "not chosen":
                long print = await Workspace.CreateTeamAsync("Print");
                await ChangeSettingsAsync(form => (form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (DailyRoutineAudience.ChosenTeams, [print]));
                break;
            case "guest":
                await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = ArtId, PersonId = Huda.Id, Role = TeamRole.Guest }, Ct);
                break;
            case "turned off":
                await ChangeSettingsAsync(form => form.IsDailyRoutineOn = false);
                break;
            case "no reminder":
                await ChangeSettingsAsync(form => form.DailyRoutineReminder = DailyRoutineReminder.None);
                break;
            case "skip date":
                await ChangeSettingsAsync(form => form.DailyRoutineSkipDates = [TODAY]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(why), why, "Nothing says how the day comes to that.");
        }
    }

    private IDailyRoutineService RoutineOfHuda() => Workspace.Server.Api<IDailyRoutineService>(Huda.Browser);

    private async Task<DailyRoutinePhase> PhaseAsync() => (await RoutineOfHuda().GetAsync(Ct)).Phase;

    /// <summary>Gives <paramref name="member" />, or Huda, a task for today, which plans their work.</summary>
    private async Task PlanAsync(TestWorkspace.Member? member = null) => await SetDueAsync(await (member ?? Huda).QuickAddOwnAsync(ProjectId, "Poster"), TODAY);

    /// <summary>Gives <paramref name="member" />, or Huda, a task that is late.</summary>
    private async Task<long> AddLateTaskAsync(TestWorkspace.Member? member = null)
    {
        long task = await (member ?? Huda).QuickAddOwnAsync(ProjectId, "Banner");
        await SetDueAsync(task, TODAY.AddDays(-1));
        return task;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync(sql, Ct);
    }

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }

    /// <summary>Has Mona assign Huda a task, whose notice goes out a minute later.</summary>
    private async Task AssignAndSendAsync()
    {
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        Assert.Single(Titles);
    }

    /// <summary>How many rows each queue of Huda's Inbox has.</summary>
    private async Task<IReadOnlyList<int>> InboxAsync()
    {
        List<int> rows = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            rows.Add((await HudaInbox.GetItemsAsync(queue, Ct)).Count(item => item.IsNew));
        return rows;
    }

    private async Task AssertNothingWaitsAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Empty(await db.NoticeDeliveries.AsNoTracking().ToListAsync(Ct));
    }
}
