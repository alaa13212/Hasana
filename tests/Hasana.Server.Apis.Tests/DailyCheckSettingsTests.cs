using System.Text.Json.Nodes;
using Hasana.Application.DailyChecks;
using Hasana.Application.Refusals;
using Hasana.Application.Slack;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;
using Hasana.Domain.Slack;

namespace Hasana.Server.Apis.Tests;

public sealed class DailyCheckSettingsTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    [Fact]
    public async Task The_manifest_asks_for_more_permissions_only_while_Daily_checks_are_on()
    {
        Assert.Equal(["chat:write"], await PermissionsAsync());

        Assert.True((await Checks.TurnAsync(true, Ct)).IsOn);
        Assert.Equal(["chat:write", "channels:read", "channels:history", "groups:read", "groups:history", "users:read", "users:read.email"], await PermissionsAsync());

        Assert.False((await Checks.TurnAsync(false, Ct)).IsOn);
        Assert.Equal(["chat:write"], await PermissionsAsync());
        Assert.Equal([("False", "True"), ("True", "False")], await ChangesOfAsync(OrganisationSetting.DailyChecks));
    }

    [Fact]
    public async Task Slack_says_which_permissions_are_still_missing()
    {
        await Checks.TurnAsync(true, Ct);
        Slack.Permissions = ["chat:write", "users:read"];
        Assert.Equal(["channels:read", "channels:history", "groups:read", "groups:history", "users:read.email"], await Checks.FindMissingPermissionsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackPermissionMissing, () => Checks.GetChannelsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackPermissionMissing, () => Checks.MakeAsync(New(), Ct));

        Slack.Permissions = ["chat:write", "channels:read", "channels:history", "groups:read", "groups:history", "users:read", "users:read.email"];
        Assert.Empty(await Checks.FindMissingPermissionsAsync(Ct));
    }

    [Fact]
    public async Task The_channels_offered_are_those_Slack_shows_the_app_on_every_page()
    {
        await Checks.TurnAsync(true, Ct);
        Slack.PageSize = 1;
        Slack.Channels["C1"] = new FakeSlackChannel("archived", []) { IsArchived = true };
        Slack.Channels["C2"] = new FakeSlackChannel("open", []) { HasApp = false };
        Slack.Channels["C3"] = new FakeSlackChannel("private", []) { IsPrivate = true };
        Slack.Channels["C4"] = new FakeSlackChannel("unseen", []) { IsPrivate = true, HasApp = false };

        Assert.Equal([("daily", true), ("open", false), ("other", true), ("private", true)], (await Checks.GetChannelsAsync(Ct)).Select(channel => (channel.Name, channel.HasApp)));
    }

    [Fact]
    public async Task Only_a_workspace_admin_reads_makes_changes_or_deletes_checks()
    {
        DailyCheckView check = await MakeAsync();
        IDailyCheckService hudas = ChecksOf(Huda);

        foreach (Func<Task> call in new Func<Task>[]
                 {
                     () => hudas.GetAsync(Ct), () => hudas.TurnAsync(false, Ct), () => hudas.FindMissingPermissionsAsync(Ct), () => hudas.GetChannelsAsync(Ct), () => hudas.GetMembersAsync(check.Id, Ct),
                     () => hudas.MakeAsync(New(OTHER_CHANNEL), Ct), () => hudas.ChangeAsync(DailyCheckForm.From(check), Ct), () => hudas.DeleteAsync(check.Id, Ct),
                 })
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task Making_changing_and_deleting_a_check_is_in_the_change_list()
    {
        DailyCheckView check = await MakeAsync();
        Assert.Equal(("daily", new DailyCheckValues(ONE, Language.ENGLISH, DailyCheckValues.FIRST_REASONS), false), (check.ChannelName, check.Values, check.DidLastRunFail));

        DailyCheckForm form = DailyCheckForm.From(check);
        (form.Time, form.Language, form.Reasons) = (new TimeOnly(9, 30), Language.ARABIC, MentionReason.NoFutureDue | MentionReason.Overdue);
        Assert.Equal(new DailyCheckValues(new TimeOnly(9, 30), Language.ARABIC, MentionReason.NoFutureDue | MentionReason.Overdue), Assert.Single((await Checks.ChangeAsync(form, Ct)).Checks).Values);
        Assert.Empty((await Checks.DeleteAsync(check.Id, Ct)).Checks);

        Assert.Equal([("", "daily 13:00 en NoDailyUpdate"), ("daily 13:00 en NoDailyUpdate", "daily 09:30 ar NoFutureDue, Overdue"), ("daily 09:30 ar NoFutureDue, Overdue", "")], await ChangesOfAsync(OrganisationSetting.DailyCheck));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDailyCheck, () => Checks.DeleteAsync(check.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDailyCheck, () => Checks.ChangeAsync(form, Ct));
    }

    [Fact]
    public async Task A_check_needs_a_channel_Slack_shows_that_has_none_yet()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyChecksOff, () => Checks.MakeAsync(New(), Ct));
        await MakeAsync();
        Slack.Channels["C1"] = new FakeSlackChannel("archived", []) { IsArchived = true };

        await TestWorkspace.AssertRefusedAsync(Refusal.DailyCheckChannelTaken, () => Checks.MakeAsync(New(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSlackChannel, () => Checks.MakeAsync(New(" "), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackChannel, () => Checks.MakeAsync(New("C0GONE"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackChannel, () => Checks.MakeAsync(New("C1"), Ct));
    }

    [Fact]
    public async Task Of_two_admins_who_make_a_check_for_one_channel_at_once_one_is_refused()
    {
        await Checks.TurnAsync(true, Ct);
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Checks.MakeAsync(New(), Ct)), TestWorkspace.OutcomeAsync(() => ChecksOf(omar).MakeAsync(New(), Ct)));

        Assert.Equal([null, Refusal.DailyCheckChannelTaken], outcomes.Order());
        Assert.Single((await Checks.GetAsync(Ct)).Checks);
    }

    [Fact]
    public async Task Changes_of_two_admins_to_different_settings_stay_and_to_the_same_one_the_later_is_refused()
    {
        DailyCheckView check = await MakeAsync();
        (DailyCheckForm first, DailyCheckForm second, DailyCheckForm third) = (DailyCheckForm.From(check), DailyCheckForm.From(check), DailyCheckForm.From(check));
        (first.Time, second.Language, third.Time) = (new TimeOnly(14, 0), Language.ARABIC, new TimeOnly(15, 0));

        await Checks.ChangeAsync(first, Ct);
        await Checks.ChangeAsync(second, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyCheckChangedMeanwhile, () => Checks.ChangeAsync(third, Ct));

        Assert.Equal(new DailyCheckValues(new TimeOnly(14, 0), Language.ARABIC, DailyCheckValues.FIRST_REASONS), Assert.Single((await Checks.GetAsync(Ct)).Checks).Values);
    }

    [Fact]
    public async Task Each_check_keeps_its_own_reasons_and_each_reason_is_changed_alone()
    {
        DailyCheckView check = await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        Assert.Equal(MentionReason.NoDailyUpdate, check.Values.Reasons);
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");
        (DailyCheckForm first, DailyCheckForm second) = (DailyCheckForm.From(check), DailyCheckForm.From(check));
        first.Reasons = MentionReason.None;
        second.Reasons |= MentionReason.Overdue;

        await Task.WhenAll(Checks.ChangeAsync(first, Ct), ChecksOf(omar).ChangeAsync(second, Ct));

        Assert.Equal([MentionReason.Overdue, MentionReason.NoDailyUpdate], (await Checks.GetAsync(Ct)).Checks.Select(item => item.Values.Reasons));
        second.Reasons = (MentionReason)8;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownMentionReason, () => Checks.ChangeAsync(second, Ct));
        NewDailyCheckForm made = New();
        made.Reasons = (MentionReason)9;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownMentionReason, () => Checks.MakeAsync(made, Ct));
    }

    [Fact]
    public async Task Turning_Daily_checks_off_keeps_the_checks()
    {
        DailyCheckView check = await MakeAsync();

        Assert.Equal([check], (await Checks.TurnAsync(false, Ct)).Checks);
        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());

        Assert.Equal([check], (await Checks.TurnAsync(true, Ct)).Checks);
        await PassAndRunAsync(HOUR);
        Assert.Empty(ReportsIn());
        await PassAndRunAsync(DAY);
        Assert.Single(ReportsIn());
    }

    [Theory]
    [InlineData(FakeSlack.NEW_TOKEN, 1)]
    [InlineData(FakeSlack.OTHER_WORKSPACE_TOKEN, 0)]
    public async Task A_new_token_of_the_same_Slack_workspace_keeps_the_checks_and_one_of_another_deletes_them(string token, int kept)
    {
        await MakeAsync();

        await Connection.SaveKeysAsync(Keys(token), Ct);

        Assert.Equal(kept, (await Checks.GetAsync(Ct)).Checks.Count);
        Assert.Equal(2 - kept, (await ChangesOfAsync(OrganisationSetting.DailyCheck)).Count);
    }

    [Fact]
    public async Task Disconnecting_Slack_deletes_the_checks_and_turns_them_off()
    {
        await MakeAsync();

        await Connection.DisconnectAsync(Ct);

        DailyCheckSettings settings = await Checks.GetAsync(Ct);
        Assert.False(settings.IsOn);
        Assert.Empty(settings.Checks);
        Assert.Equal([("", "daily 13:00 en NoDailyUpdate"), ("daily 13:00 en NoDailyUpdate", "")], await ChangesOfAsync(OrganisationSetting.DailyCheck));
        Assert.Equal(("True", "False"), (await ChangesOfAsync(OrganisationSetting.DailyChecks))[^1]);
        Assert.Equal(["chat:write"], await PermissionsAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackNotConnected, () => Checks.TurnAsync(true, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackNotConnected, () => Checks.FindMissingPermissionsAsync(Ct));
    }

    [Theory]
    [InlineData("internal_error", Refusal.SlackUnreachable)]
    [InlineData("access_denied", Refusal.SlackRequestRefused)]
    [InlineData("token_revoked", Refusal.SlackNotWorking)]
    public async Task What_Slack_says_instead_of_the_channels_is_told_and_only_a_refused_token_stops_everything(string error, Refusal expected)
    {
        await Checks.TurnAsync(true, Ct);
        Slack.Errors["conversations.list"] = error;

        await TestWorkspace.AssertRefusedAsync(expected, () => Checks.GetChannelsAsync(Ct));

        bool isStopped = expected == Refusal.SlackNotWorking;
        Assert.Equal(isStopped ? SlackProblem.TokenRevoked : null, (await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Equal(isStopped ? [NoticeKind.SlackRefused] : [], await ActivityOfAsync(Workspace.Admin));
    }

    private async Task<IReadOnlyList<string>> PermissionsAsync()
    {
        SlackManifest manifest = (await Connection.GetSettingsAsync(Ct)).Manifest!;
        return JsonNode.Parse(manifest.Json)!["oauth_config"]!["scopes"]!["bot"]!.AsArray().Select(scope => scope!.GetValue<string>()).ToList();
    }
}
