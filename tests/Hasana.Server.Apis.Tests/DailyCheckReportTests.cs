using System.Net;
using Hasana.Application.DailyChecks;
using Hasana.Application.Slack;
using Hasana.Application.Tasks;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Slack;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.DailyChecks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class DailyCheckReportTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    private const string HEADING = "Name|Total|Overdue|Future Due|Daily Update";
    private const string RAMI = "rami|–|–|–|❌";

    [Fact]
    public async Task The_report_arrives_at_its_time_and_shows_those_Hasana_does_not_know_by_their_Slack_name()
    {
        await MakeAsync();
        await PassAndRunAsync(HOUR - SECOND);
        Assert.Empty(Slack.Messages);

        await PassAndRunAsync(SECOND);

        Assert.Equal([HEADING, "Huda Karim|0|0|❌|❌", RAMI], RowsOf(Assert.Single(ReportsIn())));
        Assert.Equal("Daily check", ReportsIn()[0]["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_report_is_in_the_language_of_the_check()
    {
        await MakeAsync(CHANNEL, new DailyCheckValues(ONE, Language.ARABIC, DailyCheckValues.FIRST_REASONS));

        await PassAndRunAsync(HOUR);

        Assert.Equal("الاسم|الإجمالي|المتأخرة|المستحقة لاحقًا|التحديث اليومي", RowsOf(Assert.Single(ReportsIn()))[0]);
    }

    [Fact]
    public async Task Total_counts_open_tasks_of_every_kind()
    {
        long hidden = await Huda.CreateProjectAsync("Hidden", (ArtId, ItemVisibility.Private));
        await Huda.QuickAddOwnAsync(hidden, "A private task");
        await Mona.AssignAsync(await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = TaskId, Name = "A subtask" }, Ct), Huda.Id);
        await Huda.QuickAddOwnAsync(ProjectId, "An open task");
        await Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await Huda.QuickAddOwnAsync(ProjectId, "A completed task"), Status = WorkStatus.Done }, Ct);

        Assert.Equal("Huda Karim|3|0|❌|❌", await HudasRowAsync());
    }

    [Theory]
    [InlineData(null, false, "1|0|❌")]
    [InlineData(-1, false, "1|1|❌")]
    [InlineData(0, false, "1|0|✅")]
    [InlineData(1, false, "1|0|✅")]
    [InlineData(-1, true, "1|0|✅")]
    [InlineData(null, true, "1|0|✅")]
    public async Task Overdue_and_Future_Due_follow_the_Due_date_and_its_pause(int? daysFromToday, bool isPaused, string expected)
    {
        long task = await Huda.QuickAddOwnAsync(ProjectId, "Sketch");
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, daysFromToday == null ? null : TODAY.AddDays(daysFromToday.Value)), Ct);
        if (isPaused)
            await Workspace.PauseAsync(task);

        Assert.Equal($"Huda Karim|{expected}|❌", await HudasRowAsync());
    }

    [Fact]
    public async Task A_completed_task_due_later_is_no_future_work()
    {
        long task = await Huda.QuickAddAsync(new QuickAddForm { ProjectId = ProjectId, Name = "Sketch", OwnDueDate = TODAY.AddDays(3) });
        await Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        Assert.Equal("Huda Karim|0|0|❌|❌", await HudasRowAsync());
    }

    [Fact]
    public async Task No_report_comes_on_days_outside_the_work_week()
    {
        await MakeAsync();
        await PassAndRunAsync(HOUR);
        await PassAndRunAsync(DAY);
        await PassAndRunAsync(DAY);
        Assert.Equal(3, ReportsIn().Count);

        await PassAndRunAsync(DAY);
        await PassAndRunAsync(DAY);
        Assert.Equal(3, ReportsIn().Count);
        await PassAndRunAsync(DAY);

        Assert.Equal(4, ReportsIn().Count);
    }

    [Fact]
    public async Task Several_workers_and_a_later_time_on_the_same_day_still_make_one_report()
    {
        DailyCheckView check = await MakeAsync();
        Workspace.Server.Clock.Advance(HOUR);
        await Task.WhenAll(RunAsync(), RunAsync(), RunAsync());
        Assert.Single(ReportsIn());

        await ChangeTimeAsync(check, new TimeOnly(15, 0));
        await PassAndRunAsync(TimeSpan.FromHours(3));

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_check_made_after_its_time_posts_first_on_the_next_Working_day()
    {
        await MakeAtAsync(new TimeOnly(11, 0));
        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());

        await PassAndRunAsync(DAY);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_check_passed_over_today_still_posts_today_once_moved_to_a_time_ahead()
    {
        DailyCheckView check = await MakeAtAsync(new TimeOnly(11, 0));
        await RunAsync();
        Assert.Empty(ReportsIn());

        await ChangeTimeAsync(check, ONE);
        await PassAndRunAsync(HOUR);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_report_Slack_refused_is_not_made_again_that_day_at_a_later_time()
    {
        DailyCheckView check = await MakeAsync();
        Slack.Error = "channel_not_found";
        await PassAndRunAsync(HOUR);
        Slack.Error = null;

        await ChangeTimeAsync(check, new TimeOnly(15, 0));
        await PassAndRunAsync(TimeSpan.FromHours(3));

        Assert.Empty(ReportsIn());
    }

    [Fact]
    public async Task A_check_moved_to_a_later_time_while_its_report_is_posted_posts_no_other_that_day()
    {
        DailyCheckView check = await MakeAsync();
        TaskCompletionSource released = new();
        Slack.HeldUntil = released.Task;
        Workspace.Server.Clock.Advance(HOUR);
        Task running = RunAsync();
        await WaitForAsync(() => Slack.Asked == 1);

        await ChangeTimeAsync(check, new TimeOnly(15, 0));
        released.SetResult();
        await running;
        await PassAndRunAsync(TimeSpan.FromHours(3));

        Assert.Single(ReportsIn());
        Assert.False(await DidLastRunFailAsync());
    }

    [Fact]
    public async Task A_check_made_while_the_time_zone_changes_posts_nothing_at_once()
    {
        await Checks.TurnAsync(true, Ct);
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");

        Assert.Equal((null, null), await Workspace.Server.InTurnAsync($"SELECT 1 FROM people WHERE id = {omar.Id} FOR UPDATE", (
            () => ChecksOf(omar).MakeAsync(New(), Ct),
            () => ChangeSettingsAsync(form => form.TimeZone = "Asia/Tokyo"))));
        await RunAsync();

        Assert.Empty(ReportsIn());
    }

    [Fact]
    public async Task No_save_has_a_report_posted_at_once()
    {
        DailyCheckView check = await MakeAtAsync(new TimeOnly(18, 0));

        await ChangeTimeAsync(check, new TimeOnly(11, 0));
        await RunAsync();
        await PassAndRunAsync(DAY);
        Assert.Single(ReportsIn());

        await ChangeSettingsAsync(form => form.IsSlackOn = false);
        await PassAndRunAsync(DAY);
        await ChangeSettingsAsync(form => form.IsSlackOn = true);
        await RunAsync();
        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task Another_time_zone_or_work_week_has_no_report_posted_at_once()
    {
        await MakeAsync();
        await ChangeSettingsAsync(form => form.TimeZone = "Asia/Tokyo");
        await RunAsync();
        Assert.Empty(ReportsIn());
        await ChangeSettingsAsync(form => form.TimeZone = "Asia/Riyadh");
        await ChangeSettingsAsync(form => form.WorkWeek = [DayOfWeek.Monday]);
        await PassAndRunAsync(DAY + HOUR);

        await ChangeSettingsAsync(form => form.WorkWeek = [DayOfWeek.Wednesday, DayOfWeek.Thursday]);
        await RunAsync();
        Assert.Empty(ReportsIn());
        await PassAndRunAsync(DAY);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task Turning_Slack_off_for_everyone_stops_the_reports_and_the_settings_say_so()
    {
        await MakeAsync();
        await ChangeSettingsAsync(form => form.IsSlackOn = false);

        await PassAndRunAsync(HOUR);

        Assert.Empty(ReportsIn());
        Assert.False((await Checks.GetAsync(Ct)).IsSlackOn);
    }

    [Fact]
    public async Task Everyone_is_in_the_report_when_Slack_lists_them_in_pages_and_the_table_needs_several_messages()
    {
        List<string> members = [HUDAS_ACCOUNT];
        for (int number = 1; number <= 230; number++)
        {
            string id = $"U{number:000}";
            members.Add(id);
            Slack.Accounts[id] = new FakeSlackAccount($"Person {number:000}");
        }

        Slack.Accounts["U0GUEST"] = new FakeSlackAccount("Zain from elsewhere") { IsOfOtherWorkspace = true };
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [.. members, "U0GUEST"]);
        Slack.PageSize = 40;
        await MakeAsync();

        await RunWhileTimePassesAsync(HOUR);

        IReadOnlyList<IReadOnlyList<string>> tables = ReportsIn().Select(RowsOf).ToList();
        Assert.Equal(3, tables.Count);
        Assert.All(tables, table => Assert.Equal(HEADING, table[0]));
        Assert.All(tables, table => Assert.InRange(table.Count, 2, 100));
        Assert.Equal(["Huda Karim", .. Enumerable.Range(1, 230).Select(number => $"Person {number:000}"), "Zain from elsewhere"], tables.SelectMany(table => table.Skip(1)).Select(row => row.Split('|')[0]));
    }

    [Fact]
    public async Task Long_names_are_split_over_messages_before_Slack_would_refuse_them()
    {
        string[] members = Enumerable.Range(1, 90).Select(number => $"U{number:000}").ToArray();
        foreach (string member in members)
            Slack.Accounts[member] = new FakeSlackAccount(member + new string('x', 200));
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", members);
        await MakeAsync();

        await RunWhileTimePassesAsync(HOUR);

        IReadOnlyList<IReadOnlyList<string>> tables = ReportsIn().Select(RowsOf).ToList();
        Assert.Equal(90, tables.Sum(table => table.Count - 1));
        Assert.All(tables, table => Assert.InRange(table.Sum(row => row.Replace("|", string.Empty, StringComparison.Ordinal).Length), 1, 10_000));
    }

    [Fact]
    public async Task Bots_apps_Slackbot_and_closed_accounts_are_left_out_and_rows_are_in_the_order_of_the_names_shown()
    {
        Slack.Accounts["U1"] = new FakeSlackAccount("A bot") { IsBot = true };
        Slack.Accounts["USLACKBOT"] = new FakeSlackAccount("Slackbot");
        Slack.Accounts["U2"] = new FakeSlackAccount("A leaver") { IsClosed = true };
        Slack.Accounts["U3"] = new FakeSlackAccount("adam");
        Slack.Accounts["U4"] = new FakeSlackAccount("Zara", " ");
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", ["U4", "USLACKBOT", RAMIS_ACCOUNT, "U1", HUDAS_ACCOUNT, "U2", "U3"]);
        await MakeAsync();

        await PassAndRunAsync(HOUR);

        Assert.Equal(["adam", "Huda Karim", "rami", "Zara"], RowsOf(Assert.Single(ReportsIn())).Skip(1).Select(row => row.Split('|')[0]));
    }

    [Theory]
    [InlineData("user_not_visible")]
    [InlineData("user_not_found")]
    public async Task Members_Slack_does_not_describe_are_in_the_report_by_their_name_in_Hasana_or_their_Slack_id(string error)
    {
        await Mona.AssignAsync(TaskId, Huda.Id);
        Slack.Accounts[HUDAS_ACCOUNT] = new FakeSlackAccount("Huda in Slack") { IsOfOtherWorkspace = true };
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real") { IsOfOtherWorkspace = true };
        Slack.Errors["users.info"] = error;
        await MakeAsync();

        await PassAndRunAsync(HOUR);

        Assert.Equal([HEADING, "Huda Karim|1|0|❌|❌", $"{RAMIS_ACCOUNT}|–|–|–|❌"], RowsOf(Assert.Single(ReportsIn())));
    }

    [Fact]
    public async Task Only_names_of_people_are_posted_and_Slacks_own_signs_in_them_stay_plain_text()
    {
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami", "<!channel> *rami* & <@U0HUDA>");
        await Huda.QuickAddOwnAsync(ProjectId, "Sketch the hero again");
        await MakeAsync();

        await PassAndRunAsync(HOUR);

        Assert.Contains("<!channel> *rami* & <@U0HUDA>|–|–|–|❌", RowsOf(Assert.Single(ReportsIn())));
        string posted = ReportsIn()[0].ToJsonString();
        Assert.All(["Sketch", "Spring release", "Art"], name => Assert.DoesNotContain(name, posted, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("conversations.members")]
    [InlineData("conversations.history")]
    [InlineData("users.list")]
    public async Task A_Slack_that_does_not_answer_is_tried_again_the_same_day_and_holds_up_no_personal_message(string method)
    {
        await MakeAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        Slack.SilentMethods[method] = true;
        Workspace.Server.Clock.Advance(HOUR);
        Task running = RunAsync();
        await WaitForAsync(() => Slack.Calls.Contains(method));

        await Workspace.Server.SendDueNoticesAsync();
        Assert.Single(TextsToHuda());
        Assert.False(running.IsCompleted);
        Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
        await running;
        Assert.True(await DidLastRunFailAsync());

        Slack.SilentMethods.Clear();
        await PassAndRunAsync(MINUTE);
        Assert.Single(ReportsIn());
        Assert.False(await DidLastRunFailAsync());
    }

    [Fact]
    public async Task The_wait_Slack_asks_for_is_kept()
    {
        await MakeAsync();
        (Slack.Status, Slack.RetryAfter) = (HttpStatusCode.TooManyRequests, TimeSpan.FromMinutes(20));
        await PassAndRunAsync(HOUR);
        Slack.Status = null;

        await PassAndRunAsync(TimeSpan.FromMinutes(20) - SECOND);
        Assert.Empty(ReportsIn());
        await PassAndRunAsync(SECOND);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_report_not_posted_by_the_end_of_its_day_is_dropped()
    {
        await MakeAtAsync(new TimeOnly(23, 0));
        Slack.Error = "internal_error";
        await PassAndRunAsync(TimeSpan.FromHours(11));
        Slack.Error = null;

        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());
        await PassAndRunAsync(TimeSpan.FromHours(23));

        Assert.Single(ReportsIn());
    }

    [Theory]
    [InlineData("missing_scope")]
    [InlineData("restricted_action")]
    [InlineData("channel_not_found")]
    public async Task A_refusal_about_one_channel_stops_that_report_alone(string error)
    {
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        await Mona.AssignAsync(TaskId, Huda.Id);
        (Slack.Error, Slack.RefusedAccount) = (error, CHANNEL);

        await PassAndRunAsync(HOUR);
        await PassAsync(MINUTE);
        await RunAsync();

        Assert.Empty(ReportsIn());
        Assert.Single(ReportsIn(OTHER_CHANNEL));
        Assert.Single(TextsToHuda());
        Assert.Equal([("daily", true), ("other", false)], (await Checks.GetAsync(Ct)).Checks.Select(check => (check.ChannelName, check.DidLastRunFail)));
        Assert.Null((await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Empty(await ActivityOfAsync(Workspace.Admin));
        Slack.Error = null;
        await PassAndRunAsync(DAY);
        Assert.Single(ReportsIn());
    }

    [Theory]
    [InlineData("conversations.members")]
    [InlineData("conversations.history")]
    public async Task A_channel_whose_members_or_messages_Slack_does_not_give_stops_that_report_alone(string method)
    {
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        Slack.Errors[method] = "access_denied";
        Slack.RefusedChannel = CHANNEL;

        await PassAndRunAsync(HOUR);

        Assert.Empty(ReportsIn());
        Assert.Single(ReportsIn(OTHER_CHANNEL));
        Assert.Null((await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
    }

    [Fact]
    public async Task A_refused_token_stops_everything_and_tells_workspace_admins_once()
    {
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        Slack.Errors["conversations.members"] = "token_revoked";

        await PassAndRunAsync(HOUR);
        await PassAndRunAsync(MINUTE);

        Assert.Equal(SlackProblem.TokenRevoked, (await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Equal(SlackObstacle.NotWorking, (await LinkOf(Huda).GetAsync(Ct)).Obstacle);
        Assert.Equal([NoticeKind.SlackRefused], await ActivityOfAsync(Workspace.Admin));
        Slack.Errors.Clear();
        await Connection.SaveKeysAsync(Keys(FakeSlack.NEW_TOKEN), Ct);
        await RunAsync();
        Assert.Empty(Slack.Messages);
    }

    [Fact]
    public async Task What_is_left_of_a_report_goes_out_after_trouble_without_anyone_twice()
    {
        string[] members = await PostFirstPartAsync();
        Assert.Single(ReportsIn());

        Slack.Error = null;
        await PassAndRunAsync(MINUTE);

        Assert.Equal(members, ReportsIn().SelectMany(report => RowsOf(report).Skip(1)).Select(row => row.Split('|')[0]));
        Assert.Equal([1, 0], ReportsIn().Select(report => OpeningOf(report).Count));
        Assert.Empty(await ReportedAccountsAsync());
        Assert.False(await DidLastRunFailAsync());
    }

    [Theory]
    [InlineData("the day ends")]
    [InlineData("the day ends while they are off")]
    [InlineData("they are turned off")]
    [InlineData("it is passed over")]
    public async Task A_report_posted_in_part_and_dropped_keeps_no_accounts_and_counts_as_failed(string ending)
    {
        await PostFirstPartAsync();
        Assert.NotEmpty(await ReportedAccountsAsync());
        Slack.Error = null;

        if (ending == "it is passed over")
            await ChangeSettingsAsync(form => form.TimeZone = "Asia/Dubai");
        else if (ending != "the day ends")
            await Checks.TurnAsync(false, Ct);
        await PassAndRunAsync(ending.StartsWith("the day ends", StringComparison.Ordinal) ? TimeSpan.FromHours(12) : MINUTE);

        Assert.Empty(await ReportedAccountsAsync());
        Assert.True(await DidLastRunFailAsync());
        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_worker_that_stopped_while_posting_leaves_no_second_report()
    {
        await MakeAsync();
        TaskCompletionSource never = new();
        Slack.HeldUntil = never.Task;
        Workspace.Server.Clock.Advance(HOUR);
        _ = RunAsync();
        await WaitForAsync(() => Slack.Asked == 1);
        Slack.HeldUntil = null;

        await PassAndRunAsync(SECOND);
        Assert.Equal(1, Slack.Asked);
        await EndLeaseAsync();
        await RunAsync();

        Assert.Equal(1, Slack.Asked);
        Assert.True(await DidLastRunFailAsync());
    }

    [Fact]
    public async Task The_rest_of_a_report_goes_out_after_a_worker_stopped_while_posting_and_the_report_counts_as_failed()
    {
        string[] members = await MakeLongAsync();
        TaskCompletionSource never = new();
        Slack.HeldUntil = never.Task;
        Workspace.Server.Clock.Advance(HOUR);
        _ = RunAsync();
        await WaitForAsync(() => Slack.Asked == 1);
        Slack.HeldUntil = null;
        await EndLeaseAsync();

        await RunAsync();

        Assert.Equal(members[99..], RowsOf(Assert.Single(ReportsIn())).Skip(1).Select(row => row.Split('|')[0]));
        Assert.True(await DidLastRunFailAsync());
    }

    [Fact]
    public async Task A_message_on_its_way_when_Hasana_shuts_down_arrives_and_is_known_to_have()
    {
        await MakeAsync();
        TaskCompletionSource released = new();
        Slack.HeldUntil = released.Task;
        Workspace.Server.Clock.Advance(HOUR);
        using CancellationTokenSource stopping = new();
        Task running = Workspace.Server.RunCheckUntilAsync<DailyCheckWorker>(stopping.Token);
        await WaitForAsync(() => Slack.Asked == 1);

        await stopping.CancelAsync();
        released.SetResult();
        await Record.ExceptionAsync(() => running);
        Assert.Single(ReportsIn());
        await EndLeaseAsync();
        await RunAsync();

        Assert.Equal(1, Slack.Asked);
        Assert.False(await DidLastRunFailAsync());
    }

    [Fact]
    public async Task A_check_deleted_while_its_report_is_made_posts_nothing()
    {
        DailyCheckView check = await MakeAsync();
        Slack.SilentMethods["users.list"] = true;
        Workspace.Server.Clock.Advance(HOUR);
        Task running = RunAsync();
        await WaitForAsync(() => Slack.Calls.Contains("users.list"));

        await Checks.DeleteAsync(check.Id, Ct);
        await AdvanceUntilAsync(running);

        Assert.Empty(ReportsIn());
    }

    private Task<DailyCheckSettings> ChangeTimeAsync(DailyCheckView check, TimeOnly time) =>
        Checks.ChangeAsync(new DailyCheckForm { Id = check.Id, Before = check.Values, Time = time, Language = check.Values.Language }, Ct);

    /// <summary>Huda's row in the report of a check made now.</summary>
    private async Task<string> HudasRowAsync()
    {
        await MakeAsync();
        await PassAndRunAsync(HOUR);
        return RowsOf(Assert.Single(ReportsIn())).Single(row => row.StartsWith("Huda", StringComparison.Ordinal));
    }

    /// <summary>Makes a check for a channel whose members need two messages, and gives those members.</summary>
    private async Task<string[]> MakeLongAsync()
    {
        string[] members = Enumerable.Range(1, 150).Select(number => $"U{number:000}").ToArray();
        foreach (string member in members)
            Slack.Accounts[member] = new FakeSlackAccount(member);
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", members);
        await MakeAsync();
        return members;
    }

    /// <summary>Has the first of the two messages of a report arrive and Slack fail with the second, and gives the members.</summary>
    private async Task<string[]> PostFirstPartAsync()
    {
        string[] members = await MakeLongAsync();
        Workspace.Server.Clock.Advance(HOUR);
        Task running = RunAsync();
        await WaitForAsync(() => ReportsIn().Count == 1);
        Slack.Error = "internal_error";
        await AdvanceUntilAsync(running);
        return members;
    }

    private async Task<bool> DidLastRunFailAsync() => Assert.Single((await Checks.GetAsync(Ct)).Checks).DidLastRunFail;

    private async Task<string[]> ReportedAccountsAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return (await db.DailyChecks.SingleAsync(Ct)).ReportedAccounts;
    }

    /// <summary>Lets the process that keeps the check from others count as gone.</summary>
    private async Task EndLeaseAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.DailyChecks.ExecuteUpdateAsync(set => set.SetProperty(check => check.TakenUntil, Workspace.Server.Clock.GetUtcNow()), Ct);
    }

    private async Task RunWhileTimePassesAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await AdvanceUntilAsync(RunAsync());
    }

    /// <summary>Lets time go by until <paramref name="running" /> has ended.</summary>
    private async Task AdvanceUntilAsync(Task running)
    {
        while (!running.IsCompleted)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
            Workspace.Server.Clock.Advance(TimeSpan.FromMilliseconds(250));
        }

        await running;
    }

    private static async Task WaitForAsync(Func<bool> isSo)
    {
        while (!isSo())
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);
    }
}
