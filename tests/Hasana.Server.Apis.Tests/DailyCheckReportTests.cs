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

        await AssertReportsFromNextDayAsync();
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
        Assert.Contains($"ChannelId={CHANNEL}", Workspace.Server.Log.Single($"SlackUserId={RAMIS_ACCOUNT}"), StringComparison.Ordinal);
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
        Assert.Equal([NoticeKind.DailyCheckBroken], await ActivityOfAsync(Workspace.Admin));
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

    private Task<DailyCheckView> ChangeTimeAsync(DailyCheckView check, TimeOnly time) =>
        ChangeAsync(check, form => form.Time = time);

    /// <summary>Huda's row in the report of a check made now.</summary>
    private async Task<string> HudasRowAsync()
    {
        await MakeAsync();
        await PassAndRunAsync(HOUR);
        return RowsOf(Assert.Single(ReportsIn())).Single(row => row.StartsWith("Huda", StringComparison.Ordinal));
    }
}
