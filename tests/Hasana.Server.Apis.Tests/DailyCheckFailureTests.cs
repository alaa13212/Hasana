using System.Net;
using Hasana.Application.DailyChecks;
using Hasana.Application.Inbox;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Slack;

namespace Hasana.Server.Apis.Tests;

/// <summary>What workspace admins are told, and the settings say, while a Daily check cannot run.</summary>
public sealed class DailyCheckFailureTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    private const string ADMINS_ACCOUNT = "U0ADMIN";
    private const string REMOVED = "the app was removed";
    private const string LACKING = "a permission was taken away";
    private const string ARCHIVED = "the channel was archived";
    private const string DELETED = "the channel was deleted";
    private const string RESTRICTED = "only some may post";

    [Theory]
    [InlineData(REMOVED, DailyCheckProblem.AppNotInChannel)]
    [InlineData(LACKING, DailyCheckProblem.PermissionMissing)]
    [InlineData(ARCHIVED, DailyCheckProblem.ChannelArchived)]
    [InlineData(DELETED, DailyCheckProblem.ChannelNotFound)]
    [InlineData(RESTRICTED, DailyCheckProblem.PostingRestricted)]
    public async Task Every_workspace_admin_is_told_once_and_nobody_else_until_a_save_finds_it_repaired(string trouble, DailyCheckProblem problem)
    {
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");
        DailyCheckView check = await MakeAsync();
        Break(trouble);

        await PassAndRunAsync(HOUR);
        await PassAndRunAsync(DAY);
        await PassAndRunAsync(DAY);

        foreach ((TestWorkspace.Member admin, string text) in new[] { (Workspace.Admin, "لا يمكن إجراء المتابعة اليومية في daily"), (omar, "The daily check in daily cannot run") })
        {
            InboxItemView told = Assert.Single(await BrokenAsync(admin));
            Assert.Equal((check.Id, text, "daily", true, false), (told.DailyCheckId, Plain(told.Text), told.Subject, told.IsNew, told.Standing.IsSettled));
        }

        Assert.Empty(await BrokenAsync(Huda));
        Assert.Equal(problem, (await CheckAsync()).Problem);

        Repair();
        DailyCheckView repaired = await SaveAsync();

        Assert.Equal((null, false), (repaired.Problem, repaired.DidLastRunFail));
        foreach (TestWorkspace.Member admin in new[] { Workspace.Admin, omar })
        {
            InboxItemView kept = Assert.Single(await BrokenAsync(admin));
            Assert.Equal((false, true), (kept.IsNew, kept.Standing.IsSettled));
        }

        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());
    }

    [Fact]
    public async Task Another_reason_shows_in_the_settings_and_tells_nobody_again()
    {
        await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);

        Break(ARCHIVED);
        await PassAndRunAsync(DAY);
        Assert.Equal(DailyCheckProblem.ChannelArchived, (await CheckAsync()).Problem);
        Break(RESTRICTED);
        Assert.Equal(DailyCheckProblem.PostingRestricted, (await SaveAsync()).Problem);
        await PassAndRunAsync(DAY);

        Assert.Single(await BrokenAsync(Workspace.Admin));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_a_run_or_a_save_that_works_a_new_failure_tells_again(bool isSaved)
    {
        await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);
        Repair();

        if (isSaved)
            await SaveAsync();
        else
            await PassAndRunAsync(DAY);
        Assert.Null((await CheckAsync()).Problem);
        Assert.Equal(isSaved ? 0 : 1, ReportsIn().Count);
        Assert.False(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);

        Break(REMOVED);
        await PassAndRunAsync(DAY);
        Assert.Equal([true, false], (await BrokenAsync(Workspace.Admin)).Select(item => item.IsNew));
    }

    [Fact]
    public async Task A_save_that_finds_a_problem_tells_nobody_and_the_next_run_tells_unless_it_is_repaired_before()
    {
        await MakeAsync();
        Break(REMOVED);
        Assert.Equal(DailyCheckProblem.AppNotInChannel, (await SaveAsync()).Problem);
        Assert.Empty(await BrokenAsync(Workspace.Admin));
        Assert.Equal(0, Slack.Asked);

        Repair();
        await PassAndRunAsync(HOUR);
        Assert.Null((await CheckAsync()).Problem);
        Assert.Empty(await BrokenAsync(Workspace.Admin));

        Break(REMOVED);
        await SaveAsync();
        await PassAndRunAsync(DAY);
        Assert.Single(await BrokenAsync(Workspace.Admin));
    }

    [Fact]
    public async Task A_new_check_in_a_channel_without_the_app_says_at_once_that_it_cannot_run()
    {
        Slack.Channels[CHANNEL] = Slack.Channels[CHANNEL] with { HasApp = false };

        Assert.Equal(DailyCheckProblem.AppNotInChannel, (await MakeAsync()).Problem);
        Assert.Empty(await BrokenAsync(Workspace.Admin));
    }

    [Fact]
    public async Task Two_checks_are_told_and_repaired_apart_and_stop_nothing_else()
    {
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        Slack.Channels["C3"] = new FakeSlackChannel("third", [RAMIS_ACCOUNT]);
        await MakeAsync("C3");
        await Mona.AssignAsync(TaskId, Huda.Id);
        Break(REMOVED);
        Break(ARCHIVED, OTHER_CHANNEL);

        await PassAndRunAsync(HOUR);
        await PassAsync(MINUTE);
        Assert.Equal(["daily", "other"], (await BrokenAsync(Workspace.Admin)).Select(item => item.Subject!).Order());
        Assert.Single(ReportsIn("C3"));
        Assert.Single(TextsToHuda());

        Repair();
        await SaveAsync();
        Assert.Equal([("daily", null), ("other", DailyCheckProblem.ChannelArchived), ("third", null)],
            (await Checks.GetAsync(Ct)).Checks.Select(check => (check.ChannelName, check.Problem)));
        Assert.Equal([("daily", false), ("other", true)], (await BrokenAsync(Workspace.Admin)).OrderBy(item => item.Subject).Select(item => (item.Subject!, item.IsNew)));
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("disconnected")]
    public async Task The_notice_of_a_check_that_is_gone_is_new_no_more_and_stays_in_Activity(string ending)
    {
        DailyCheckView check = await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);

        if (ending == "deleted")
            await Checks.DeleteAsync(check.Id, Ct);
        else
            await Connection.DisconnectAsync(Ct);

        InboxItemView kept = Assert.Single(await BrokenAsync(Workspace.Admin));
        Assert.Equal((false, true, "لا يمكن إجراء المتابعة اليومية في daily"), (kept.IsNew, kept.Standing.IsSettled, Plain(kept.Text)));
    }

    [Theory]
    [InlineData("silent")]
    [InlineData("internal_error")]
    [InlineData("asks to wait")]
    [InlineData("fetch_members_failed")]
    [InlineData("external_channel_migrating")]
    [InlineData("invalid_cursor")]
    public async Task Trouble_that_passes_tells_nobody_and_leaves_what_is_known_of_the_check(string trouble)
    {
        await MakeAsync();
        if (trouble == "asks to wait")
            (Slack.Status, Slack.RetryAfter) = (HttpStatusCode.TooManyRequests, MINUTE);
        else if (trouble == "internal_error")
            Slack.Error = trouble;
        else if (trouble == "silent")
            Slack.SilentMethods["conversations.members"] = true;
        else
            Slack.Errors["conversations.members"] = trouble;

        await RunWhileTimePassesAsync(HOUR);
        Assert.Null((await CheckAsync()).Problem);
        Assert.Empty(await ActivityOfAsync(Workspace.Admin));

        (Slack.Status, Slack.Error) = (null, null);
        Slack.SilentMethods.Clear();
        Slack.Errors.Clear();
        await PassAndRunAsync(TimeSpan.FromMinutes(5));
        Assert.Single(ReportsIn());
    }

    [Theory]
    [InlineData("auth.test")]
    [InlineData("conversations.info")]
    public async Task A_save_is_kept_and_leaves_the_failure_when_Slack_does_not_answer(string method)
    {
        await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);
        Repair();
        Slack.Errors[method] = "internal_error";

        DailyCheckView saved = await SaveAsync(new TimeOnly(15, 0));

        Assert.Equal((new TimeOnly(15, 0), DailyCheckProblem.AppNotInChannel), (saved.Values.Time, saved.Problem));
        Assert.True(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);
    }

    [Fact]
    public async Task A_save_is_kept_and_leaves_the_failure_when_Slack_never_answers()
    {
        await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);
        Repair();
        Slack.SilentMethods["conversations.info"] = true;

        Task<DailyCheckView> saving = SaveAsync(new TimeOnly(15, 0));
        await AdvanceUntilAsync(saving);

        DailyCheckView saved = await saving;
        Assert.Equal((new TimeOnly(15, 0), DailyCheckProblem.AppNotInChannel), (saved.Values.Time, saved.Problem));
        Assert.True(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);
    }

    [Fact]
    public async Task A_save_does_not_end_a_failure_whose_reason_Slack_does_not_tell_of()
    {
        await MakeAsync();
        (Slack.Error, Slack.RefusedAccount) = ("restricted_action", CHANNEL);
        await PassAndRunAsync(HOUR);
        Slack.Channels[CHANNEL] = Slack.Channels[CHANNEL] with { IsReadOnly = null };
        DailyCheckView restricted = await SaveAsync();
        Assert.Equal((DailyCheckProblem.PostingRestricted, false), (restricted.Problem, restricted.CanLookShowRepair));

        Slack.Error = "access_denied";
        await PassAndRunAsync(DAY);
        DailyCheckView refused = await SaveAsync();
        Assert.Equal((DailyCheckProblem.Refused, false), (refused.Problem, refused.CanLookShowRepair));

        Slack.Error = null;
        await PassAndRunAsync(DAY);
        Assert.Null((await CheckAsync()).Problem);
        Assert.Single(await BrokenAsync(Workspace.Admin));
    }

    [Theory]
    [InlineData(false, SlackPermissions.PRIVATE_CHANNELS, null)]
    [InlineData(false, SlackPermissions.PUBLIC_CHANNELS, DailyCheckProblem.PermissionMissing)]
    [InlineData(true, SlackPermissions.PUBLIC_CHANNELS, null)]
    [InlineData(true, SlackPermissions.PRIVATE_CHANNELS, DailyCheckProblem.PermissionMissing)]
    [InlineData(false, SlackPermissions.WRITE, DailyCheckProblem.PermissionMissing)]
    [InlineData(true, SlackPermissions.PEOPLE, DailyCheckProblem.PermissionMissing)]
    public async Task Only_a_permission_the_report_of_that_channel_needs_keeps_the_check_from_running(bool isPrivate, string lacking, DailyCheckProblem? problem)
    {
        Slack.Channels[CHANNEL] = Slack.Channels[CHANNEL] with { IsPrivate = isPrivate };
        await MakeAsync();
        Slack.Permissions = SlackPermissions.FOR_REPORTS.Except([lacking]).ToList();

        Assert.Equal(problem, (await SaveAsync()).Problem);
        await PassAndRunAsync(HOUR);

        Assert.Equal(problem, (await CheckAsync()).Problem);
        Assert.Equal(problem is null ? 1 : 0, ReportsIn().Count);
        Assert.Equal(problem is null ? 0 : 1, (await BrokenAsync(Workspace.Admin)).Count);
    }

    [Fact]
    public async Task A_message_that_arrived_ends_the_failure_though_another_of_the_report_was_never_answered_for()
    {
        await MakeLongAsync();
        FakeSlackChannel working = Slack.Channels[CHANNEL];
        Slack.Channels[CHANNEL] = working with { HasApp = false };
        await PassAndRunAsync(HOUR);
        Slack.Channels[CHANNEL] = working;
        Slack.HeldUntil = new TaskCompletionSource().Task;
        int asked = Slack.Asked;
        Workspace.Server.Clock.Advance(DAY);
        _ = RunAsync();
        await WaitForAsync(() => Slack.Asked > asked);
        Slack.HeldUntil = null;

        await EndLeaseAsync();
        await RunAsync();

        Assert.Single(ReportsIn());
        DailyCheckView check = await CheckAsync();
        Assert.Equal((null, true), (check.Problem, check.DidLastRunFail));
        Assert.False(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);
        Slack.Channels[CHANNEL] = working with { HasApp = false };
        await PassAndRunAsync(DAY);
        Assert.Equal([true, false], (await BrokenAsync(Workspace.Admin)).Select(item => item.IsNew));
    }

    [Fact]
    public async Task A_refusal_in_the_middle_of_a_report_tells_once()
    {
        await MakeLongAsync();
        Workspace.Server.Clock.Advance(HOUR);
        Task running = RunAsync();
        await WaitForAsync(() => ReportsIn().Count == 1);
        Slack.Channels[CHANNEL] = Slack.Channels[CHANNEL] with { HasApp = false };
        await AdvanceUntilAsync(running);
        await PassAndRunAsync(MINUTE);

        Assert.Single(ReportsIn());
        Assert.Equal(DailyCheckProblem.AppNotInChannel, (await CheckAsync()).Problem);
        Assert.True(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);
    }

    [Fact]
    public async Task Several_workers_tell_once()
    {
        await MakeAsync();
        Break(REMOVED);
        Workspace.Server.Clock.Advance(HOUR);

        await Task.WhenAll(RunAsync(), RunAsync(), RunAsync());

        Assert.Single(await BrokenAsync(Workspace.Admin));
    }

    [Theory]
    [InlineData("auth.test", "token_revoked", "Slack messages stopped")]
    [InlineData("conversations.info", "token_revoked", "Slack messages stopped")]
    [InlineData("conversations.info", "access_denied", "cannot run in ChannelId=C0DAILY")]
    public async Task The_log_names_Slacks_reason_for_what_a_save_finds(string method, string error, string told)
    {
        await MakeAsync();
        Slack.Errors[method] = error;

        await SaveAsync();

        Assert.Contains($"Error={error}", Workspace.Server.Log.Single(told), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_token_makes_only_the_notice_about_Slack_and_the_settings_say_so(bool isSaved)
    {
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        Slack.Errors[isSaved ? "auth.test" : "conversations.members"] = "token_revoked";

        if (isSaved)
            await SaveAsync();
        await PassAndRunAsync(HOUR);
        await PassAndRunAsync(DAY);

        Assert.Equal([NoticeKind.SlackRefused], await ActivityOfAsync(Workspace.Admin));
        DailyCheckSettings settings = await Checks.GetAsync(Ct);
        Assert.True(settings.IsSlackRefused);
        Assert.All(settings.Checks, check => Assert.Null(check.Problem));
        Assert.Equal(SlackProblem.TokenRevoked, (await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
    }

    [Fact]
    public async Task A_later_workspace_admin_sees_the_failure_in_the_settings_and_is_not_told()
    {
        await MakeAsync();
        Break(REMOVED);
        await PassAndRunAsync(HOUR);

        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");
        await PassAndRunAsync(DAY);

        Assert.Equal(DailyCheckProblem.AppNotInChannel, Assert.Single((await ChecksOf(omar).GetAsync(Ct)).Checks).Problem);
        Assert.Empty(await BrokenAsync(omar));
    }

    [Theory]
    [InlineData(NoticeChannel.Push, true)]
    [InlineData(NoticeChannel.Push, false)]
    [InlineData(NoticeChannel.Slack, true)]
    [InlineData(NoticeChannel.Slack, false)]
    public async Task The_notice_follows_the_choices_of_the_admin_for_a_Notice_channel(NoticeChannel channel, bool isOn)
    {
        using FakePushDevice phone = new();
        if (channel == NoticeChannel.Push)
            await PushOf(Workspace.Admin).TurnOnAsync(phone.Form, Ct);
        else
            await LinkAsync(Workspace.Admin, ADMINS_ACCOUNT);
        await Workspace.Server.Api<INoticeChoiceService>(Workspace.Admin.Browser).SetAsync(new NoticeChoiceForm { Channel = channel, Topic = NoticeTopic.RestOfActivity, IsOn = isOn }, Ct);
        await MakeAsync();
        Break(REMOVED);

        await PassAndRunAsync(HOUR);
        await PassAsync(MINUTE);

        string told = string.Join('\n', channel == NoticeChannel.Push ? Service.MessagesOf(phone).Select(message => Of(message, "title")) : Slack.TextsTo(ADMINS_ACCOUNT));
        Assert.Equal(isOn, Plain(told).Contains("لا يمكن إجراء المتابعة اليومية في daily", StringComparison.Ordinal));
        Assert.Equal(isOn, told.Length > 0);
    }

    [Fact]
    public async Task A_save_that_looked_before_a_run_failed_does_not_end_the_failure()
    {
        await MakeAsync();
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Slack.HeldMethods["conversations.info"] = released.Task;
        Workspace.Server.Clock.Advance(HOUR);
        int asked = Slack.Calls.Count;
        Task<DailyCheckView> saving = SaveAsync();
        await WaitForAsync(() => Slack.Calls.Count > asked);

        Break(REMOVED);
        await RunAsync();
        Repair();
        released.SetResult();
        await saving;

        Assert.Equal(DailyCheckProblem.AppNotInChannel, (await CheckAsync()).Problem);
        Assert.True(Assert.Single(await BrokenAsync(Workspace.Admin)).IsNew);
    }

    private void Break(string trouble, string channel = CHANNEL)
    {
        FakeSlackChannel working = new(channel == CHANNEL ? "daily" : "other", [HUDAS_ACCOUNT, RAMIS_ACCOUNT]);
        if (trouble == LACKING)
            Slack.Permissions = SlackPermissions.FOR_REPORTS.Except([SlackPermissions.PEOPLE]).ToList();
        else if (trouble == DELETED)
            Slack.Channels.TryRemove(channel, out _);
        else
            Slack.Channels[channel] = working with { HasApp = trouble != REMOVED, IsArchived = trouble == ARCHIVED, IsReadOnly = trouble == RESTRICTED };
    }

    /// <summary>Makes all well again with the first channel.</summary>
    private void Repair()
    {
        Slack.Permissions = SlackPermissions.FOR_REPORTS;
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [HUDAS_ACCOUNT, RAMIS_ACCOUNT]);
    }

    private async Task<DailyCheckView> CheckAsync() => (await Checks.GetAsync(Ct)).Checks.Single(check => check.ChannelName == "daily");

    /// <summary>Saves the first check, at another time if <paramref name="time" /> gives one, and gives what the settings then say of it.</summary>
    private async Task<DailyCheckView> SaveAsync(TimeOnly? time = null)
    {
        DailyCheckForm form = DailyCheckForm.From(await CheckAsync());
        form.Time = time ?? form.Time;
        return (await Checks.ChangeAsync(form, Ct)).Checks.Single(check => check.Id == form.Id);
    }

    /// <summary>The notices of <paramref name="member" /> that a check cannot run, newest first.</summary>
    private async Task<IReadOnlyList<InboxItemView>> BrokenAsync(TestWorkspace.Member member) =>
        (await Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.DailyCheckBroken).ToList();
}
