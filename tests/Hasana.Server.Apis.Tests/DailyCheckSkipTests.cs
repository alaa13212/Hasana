using Hasana.Application.DailyChecks;
using Hasana.Application.Refusals;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class DailyCheckSkipTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    private const string PALM_TREE = "palm_tree";
    private const string THERMOMETER_FACE = "face_with_thermometer";
    private const string HUDA = "Huda Karim";
    private const string RAMI = "rami";

    /// <summary>The time until one o'clock at night in Riyadh, when UTC still has the day before.</summary>
    private static readonly TimeSpan TO_ONE_AT_NIGHT = TimeSpan.FromHours(13);

    private static readonly DateOnly TOMORROW = TODAY.AddDays(1);
    private static readonly ChannelMember RAMIS = new(RAMIS_ACCOUNT, string.Empty);
    private static readonly ChannelMember HUDAS = new(HUDAS_ACCOUNT, string.Empty);

    [Fact]
    public async Task Someone_left_out_is_not_in_that_report_and_still_in_those_of_other_checks()
    {
        await MakeAsync(OTHER_CHANNEL);
        await ChangeAsync(await MakeAsync(), form => form.LeftOut = [RAMIS]);

        await PassAndRunAsync(HOUR);

        Assert.Equal([HUDA], NamesIn(CHANNEL));
        Assert.Equal([RAMI], NamesIn(OTHER_CHANNEL));
    }

    [Fact]
    public async Task Someone_left_out_who_leaves_the_channel_and_comes_back_is_still_left_out()
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => form.LeftOut = [RAMIS]);
        FakeSlackChannel channel = Slack.Channels[CHANNEL];
        Slack.Channels[CHANNEL] = channel with { Members = [HUDAS_ACCOUNT] };
        Assert.Equal([HUDA], (await Checks.GetMembersAsync(check.Id, Ct)).Select(member => member.Name));
        await ChangeAsync(check, form => form.LeftOut = [RAMIS, HUDAS]);
        await ChangeAsync(Assert.Single((await Checks.GetAsync(Ct)).Checks), form => form.LeftOut = [RAMIS]);

        Slack.Channels[CHANNEL] = channel;
        await PassAndRunAsync(HOUR);

        Assert.Equal([HUDA], NamesIn(CHANNEL));
        Assert.Equal(RAMI, Assert.Single(Assert.Single((await Checks.GetAsync(Ct)).Checks).Values.LeftOut).Name);
    }

    [Fact]
    public async Task The_members_offered_are_the_people_in_the_channel_by_their_names_in_the_report()
    {
        Slack.Accounts["U0BOT"] = new FakeSlackAccount("Helper") { IsBot = true };
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [RAMIS_ACCOUNT, HUDAS_ACCOUNT, "U0BOT"]);
        DailyCheckView check = await MakeAsync();

        Assert.Equal([(HUDAS_ACCOUNT, HUDA), (RAMIS_ACCOUNT, RAMI)], (await Checks.GetMembersAsync(check.Id, Ct)).Select(member => (member.AccountId, member.Name)));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDailyCheck, () => Checks.GetMembersAsync(check.Id + 1, Ct));
        Slack.Errors["conversations.members"] = "internal_error";
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackUnreachable, () => Checks.GetMembersAsync(check.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackUnreachable, () => ChangeAsync(check, form => form.LeftOut = [RAMIS]));
    }

    [Fact]
    public async Task Only_a_member_of_the_channel_can_be_left_out()
    {
        DailyCheckView check = await MakeAsync(OTHER_CHANNEL);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownChannelMember, () => ChangeAsync(check, form => form.LeftOut = [HUDAS]));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownChannelMember, () => ChangeAsync(check, form => form.LeftOut = [new ChannelMember(string.Empty, HUDA)]));
    }

    [Fact]
    public async Task A_new_check_skips_the_palm_tree_and_the_thermometer_face_and_each_keeps_its_own_list()
    {
        DailyCheckView other = await MakeAsync(OTHER_CHANNEL);
        DailyCheckView check = await MakeAsync();
        Assert.Equal([PALM_TREE, THERMOMETER_FACE], check.Values.LeaveEmoji);

        await ChangeAsync(check, form => form.LeaveEmoji = []);
        SetStatus(RAMIS_ACCOUNT, ":palm_tree:");
        await PassAndRunAsync(HOUR);

        Assert.Equal([HUDA, RAMI], NamesIn(CHANNEL));
        Assert.Empty(ReportsIn(OTHER_CHANNEL));
        Assert.Equal([PALM_TREE, THERMOMETER_FACE], (await Checks.GetAsync(Ct)).Checks.Single(view => view.Id == other.Id).Values.LeaveEmoji);
    }

    [Theory]
    [InlineData(":palm_tree:", "", true)]
    [InlineData(":face_with_thermometer:", "Back soon", true)]
    [InlineData(":al-noor_leave:", "", true)]
    [InlineData(":wave::skin-tone-3:", "", true)]
    [InlineData(":house:", "Vacationing", false)]
    [InlineData("", "Vacationing", false)]
    public async Task Only_the_emoji_of_a_status_says_who_is_on_leave(string emoji, string words, bool isSkipped)
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => form.LeaveEmoji = [.. form.LeaveEmoji, ":Al-Noor_leave:", " wave "]);
        Assert.Equal([PALM_TREE, THERMOMETER_FACE, "al-noor_leave", "wave"], check.Values.LeaveEmoji);
        Slack.Accounts[HUDAS_ACCOUNT] = Slack.Accounts[HUDAS_ACCOUNT] with { StatusEmoji = emoji, StatusText = words };

        await PassAndRunAsync(HOUR);

        Assert.Equal(isSkipped ? [RAMI] : [HUDA, RAMI], NamesIn(CHANNEL));
        Assert.Equal(!isSkipped, Assert.Single(ReportsIn()).ToJsonString().Contains("Huda", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task A_status_counts_until_the_time_Slack_gave_for_its_end(int secondsAfterReport, bool isSkipped)
    {
        await MakeAsync();
        Slack.Accounts[HUDAS_ACCOUNT] = Slack.Accounts[HUDAS_ACCOUNT] with { StatusEmoji = ":palm_tree:", StatusEndsAt = Workspace.Server.Clock.GetUtcNow() + HOUR + secondsAfterReport * SECOND };

        await PassAndRunAsync(HOUR);

        Assert.Equal(isSkipped ? [RAMI] : [HUDA, RAMI], NamesIn(CHANNEL));
    }

    [Fact]
    public async Task The_status_that_counts_is_the_one_at_the_time_of_the_report()
    {
        await MakeAsync();
        SetStatus(HUDAS_ACCOUNT, ":palm_tree:");
        await PassAndRunAsync(HOUR);
        Assert.Equal([RAMI], NamesIn(CHANNEL));

        SetStatus(HUDAS_ACCOUNT, string.Empty);
        SetStatus(RAMIS_ACCOUNT, ":face_with_thermometer:");
        await PassAndRunAsync(DAY);

        Assert.Equal([HUDA], NamesIn(CHANNEL));
    }

    [Fact]
    public async Task Nothing_is_posted_and_nothing_failed_when_everybody_is_skipped()
    {
        await ChangeAsync(await MakeAsync(), form => form.LeftOut = [RAMIS]);
        SetStatus(HUDAS_ACCOUNT, ":palm_tree:");

        await PassAndRunAsync(HOUR);
        SetStatus(HUDAS_ACCOUNT, string.Empty);
        await PassAndRunAsync(HOUR);

        Assert.Empty(ReportsIn());
        Assert.False(Assert.Single((await Checks.GetAsync(Ct)).Checks).DidLastRunFail);
        await PassAndRunAsync(DAY);
        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_Skip_date_has_no_report_and_the_next_Working_day_has_its_own()
    {
        await MakeAsync(OTHER_CHANNEL);
        await ChangeAsync(await MakeAsync(), form => form.SkipDates = [TODAY, TODAY.AddDays(30)]);

        await PassAndRunAsync(HOUR);
        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());
        Assert.Single(ReportsIn(OTHER_CHANNEL));

        await PassAndRunAsync(DAY - 2 * HOUR);
        Assert.Empty(ReportsIn());
        await PassAndRunAsync(HOUR);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_day_that_stops_being_a_Skip_date_after_the_time_has_no_report()
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => form.SkipDates = [TODAY]);
        await PassAndRunAsync(HOUR);

        await ChangeAsync(check, form => form.SkipDates = []);
        await AssertReportsFromNextDayAsync();
    }

    [Fact]
    public async Task A_day_that_stops_being_a_Skip_date_before_the_time_has_its_report()
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => form.SkipDates = [TODAY]);

        await ChangeAsync(check, form => form.SkipDates = []);
        await PassAndRunAsync(HOUR);

        Assert.Single(ReportsIn());
    }

    [Fact]
    public async Task A_report_in_trouble_is_not_tried_again_once_its_day_is_a_Skip_date()
    {
        DailyCheckView check = await MakeAsync();
        Slack.Error = "internal_error";
        await PassAndRunAsync(HOUR);
        Slack.Error = null;

        await ChangeAsync(check, form => form.SkipDates = [TODAY]);
        await PassAndRunAsync(HOUR);

        Assert.Empty(ReportsIn());
    }

    [Fact]
    public async Task A_past_date_cannot_be_added_and_passed_ones_are_gone_by_themselves()
    {
        DailyCheckView check = await MakeAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.SkipDatePassed, () => ChangeAsync(check, form => form.SkipDates = [TODAY.AddDays(-1)]));
        check = await ChangeAsync(check, form => form.SkipDates = [TODAY.AddDays(2), TODAY, TODAY]);
        Assert.Equal([TODAY, TODAY.AddDays(2)], check.Values.SkipDates);

        Workspace.Server.Clock.Advance(DAY);
        Assert.Equal([TODAY.AddDays(2)], Assert.Single((await Checks.GetAsync(Ct)).Checks).Values.SkipDates);
        await RunAsync();
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            Assert.Equal([TODAY.AddDays(2)], (await db.DailyChecks.SingleAsync(Ct)).SkipDates);

        check = await ChangeAsync(check, form => form.SkipDates = [.. form.SkipDates, TODAY.AddDays(5)]);
        Assert.Equal([TODAY.AddDays(2), TODAY.AddDays(5)], check.Values.SkipDates);
        Assert.Equal([("daily", "daily 2026-12-08 2026-12-10"), ("daily 2026-12-10", "daily 2026-12-10 2026-12-13")], await ChangesOfAsync(OrganisationSetting.DailyCheckSkipDates));
    }

    [Fact]
    public async Task Skip_dates_pass_by_the_date_of_the_organisation_while_UTC_has_the_day_before()
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => form.SkipDates = [TODAY, TOMORROW]);
        Workspace.Server.Clock.Advance(TO_ONE_AT_NIGHT);

        check = Assert.Single((await Checks.GetAsync(Ct)).Checks, view => view.Id == check.Id);
        Assert.Equal([TOMORROW], check.Values.SkipDates);
        await TestWorkspace.AssertRefusedAsync(Refusal.SkipDatePassed, () => ChangeAsync(check, form => form.SkipDates = [TODAY]));

        await RunAsync();
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal([TOMORROW], (await db.DailyChecks.SingleAsync(Ct)).SkipDates);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task The_date_of_the_organisation_says_whether_a_report_is_skipped_while_UTC_has_the_day_before(int daysFromToday, int reports)
    {
        await ChangeAsync(await MakeAtAsync(new TimeOnly(1, 0)), form => form.SkipDates = [TODAY.AddDays(daysFromToday)]);

        await PassAndRunAsync(TO_ONE_AT_NIGHT);

        Assert.Equal(reports, ReportsIn().Count);
    }

    [Fact]
    public async Task A_Skip_date_stays_a_Working_day()
    {
        await ChangeAsync(await MakeAsync(), form => form.SkipDates = [TODAY]);
        long task = await Huda.QuickAddOwnAsync(ProjectId, "Sketch");
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, TODAY), Ct);

        await PassAndRunAsync(DAY + HOUR);

        Assert.Contains("Huda Karim|1|1|❌|❌", RowsOf(Assert.Single(ReportsIn())));
    }

    [Theory]
    [InlineData("🌴")]
    [InlineData("on leave")]
    [InlineData("::")]
    public async Task What_no_emoji_is_called_is_refused(string name)
    {
        DailyCheckView check = await MakeAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLeaveEmoji, () => ChangeAsync(check, form => form.LeaveEmoji = [name]));
    }

    [Fact]
    public async Task Lists_longer_than_they_may_be_are_refused()
    {
        DailyCheckView check = await MakeAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyLeaveEmoji, () => ChangeAsync(check, form => form.LeaveEmoji = Enumerable.Range(0, 51).Select(number => $"leave{number}").ToList()));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySkipDates, () => ChangeAsync(check, form => form.SkipDates = Enumerable.Range(0, 367).Select(TODAY.AddDays).ToList()));
    }

    [Fact]
    public async Task Each_list_that_changed_has_its_own_entry_in_the_change_list()
    {
        DailyCheckView check = await ChangeAsync(await MakeAsync(), form => (form.LeftOut, form.LeaveEmoji, form.SkipDates) = ([RAMIS, HUDAS], [PALM_TREE], [TODAY]));
        await ChangeAsync(check, form => form.LeftOut = [HUDAS]);
        await ChangeAsync(Assert.Single((await Checks.GetAsync(Ct)).Checks), form => form.LeaveEmoji = form.LeaveEmoji.Reverse().ToList());

        Assert.Equal([("daily", "daily rami Huda Karim"), ("daily rami Huda Karim", "daily Huda Karim")], await ChangesOfAsync(OrganisationSetting.DailyCheckLeftOut));
        Assert.Equal([("daily palm_tree face_with_thermometer", "daily palm_tree")], await ChangesOfAsync(OrganisationSetting.DailyCheckLeaveEmoji));
        Assert.Equal([("daily", "daily 2026-12-08")], await ChangesOfAsync(OrganisationSetting.DailyCheckSkipDates));
        Assert.Single(await ChangesOfAsync(OrganisationSetting.DailyCheck));
    }

    [Fact]
    public async Task Changes_of_two_admins_to_different_lists_stay_and_to_the_same_one_the_later_is_refused()
    {
        DailyCheckView read = await MakeAsync();
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");

        await ChangeAsync(read, form => form.LeftOut = [RAMIS]);
        await ChecksOf(omar).ChangeAsync(Edited(read, form => form.SkipDates = [TODAY]), Ct);
        await ChecksOf(omar).ChangeAsync(Edited(read, form => form.LeaveEmoji = [PALM_TREE]), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyCheckChangedMeanwhile, () => ChecksOf(omar).ChangeAsync(Edited(read, form => form.LeftOut = [HUDAS]), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyCheckChangedMeanwhile, () => ChangeAsync(read, form => form.LeaveEmoji = []));
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyCheckChangedMeanwhile, () => ChangeAsync(read, form => form.SkipDates = [TODAY.AddDays(1)]));

        Assert.Equal(new DailyCheckValues(ONE, Language.ENGLISH, DailyCheckValues.FIRST_REASONS) { LeftOut = [RAMIS], LeaveEmoji = [PALM_TREE], SkipDates = [TODAY] }, Assert.Single((await Checks.GetAsync(Ct)).Checks).Values);
    }

    [Fact]
    public async Task Of_two_changes_to_one_list_at_once_one_is_refused()
    {
        DailyCheckView read = await MakeAsync();
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => ChangeAsync(read, form => form.SkipDates = [TODAY])),
            TestWorkspace.OutcomeAsync(() => ChecksOf(omar).ChangeAsync(Edited(read, form => form.SkipDates = [TODAY.AddDays(1)]), Ct)));

        Assert.Equal([null, Refusal.DailyCheckChangedMeanwhile], outcomes.Order());
    }

    /// <summary>The names in the last report in <paramref name="channel" />, in order.</summary>
    private IReadOnlyList<string> NamesIn(string channel) => RowsOf(ReportsIn(channel)[^1]).Skip(1).Select(row => row.Split('|')[0]).ToList();

    private void SetStatus(string account, string emoji) => Slack.Accounts[account] = Slack.Accounts[account] with { StatusEmoji = emoji };
}
