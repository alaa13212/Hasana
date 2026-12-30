using Hasana.Application.DailyChecks;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class SlackTieTests(PostgresContainer postgres) : DailyCheckTestsBase(postgres)
{
    private const string OTHER_ACCOUNT = "U0OTHER";

    /// <summary>What a change of a Slack link or a tie locks first.</summary>
    private static readonly FormattableString SLACK_HELD = $"SELECT pg_advisory_xact_lock({0x48_41_53_41_4E_53})";

    private ISlackTieService Ties => TiesOf(Workspace.Admin);

    [Fact]
    public async Task Only_a_workspace_admin_sees_makes_or_removes_ties()
    {
        await MakeAsync();
        ISlackTieService hudas = TiesOf(Huda);

        foreach (Func<Task> call in new Func<Task>[]
                 {
                     () => hudas.GetAsync(Ct), () => hudas.FindUnrecognisedAsync(Ct), () => hudas.GetPeopleToTieAsync(Ct), () => hudas.TieAsync(To(Mona), Ct),
                     () => hudas.AcceptAsync([To(Mona)], Ct), () => hudas.RemoveAsync(1, Ct),
                 })
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task A_tied_person_has_their_name_and_figures_from_the_next_report_until_the_tie_is_removed()
    {
        await MakeAsync();
        await Mona.AssignAsync(TaskId, Mona.Id);

        SlackTieView tie = Assert.Single(await Ties.TieAsync(To(Mona), Ct));
        Assert.Equal((RAMIS_ACCOUNT, "rami", Mona.Id, "Mona Al-Saud"), (tie.AccountId, tie.AccountName, tie.PersonId, tie.PersonName));
        await PassAndRunAsync(HOUR);
        Assert.Contains("Mona Al-Saud|1|0|❌", RowsOf(ReportsIn()[^1]));

        Assert.Empty(await Ties.RemoveAsync(tie.Id, Ct));
        await PassAndRunAsync(DAY);
        Assert.Contains("rami|–|–|–", RowsOf(ReportsIn()[^1]));
        Assert.Equal([("", "Mona Al-Saud rami"), ("Mona Al-Saud rami", "")], await ChangesOfAsync(OrganisationSetting.SlackTie));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackTie, () => Ties.RemoveAsync(tie.Id, Ct));
    }

    [Fact]
    public async Task No_personal_notice_goes_to_a_tied_account_and_its_person_sees_no_link()
    {
        await MakeAsync();
        await Workspace.Server.Api<INoticeChoiceService>(Mona.Browser).SetAsync(new NoticeChoiceForm { Channel = NoticeChannel.Slack, Topic = NoticeTopic.AssignedToMe, IsOn = true }, Ct);
        await Ties.TieAsync(To(Mona), Ct);

        await Huda.AssignAsync(TaskId, Mona.Id);
        await PassAsync(MINUTE);

        Assert.Empty(Slack.Messages);
        Assert.Equal(SlackLinkState.None, (await LinkOf(Mona).GetAsync(Ct)).State);
        Assert.DoesNotContain(await ActivityOfAsync(Mona), kind => kind == NoticeKind.SlackLinkRefused);
    }

    [Fact]
    public async Task The_unrecognised_members_of_every_channel_with_a_check_are_listed_once_with_whom_their_email_suggests()
    {
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Gone Person");
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(gone.Id, Ct);
        TestWorkspace.Member tied = await Workspace.AddPersonAsync("Tied Person");
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real", "rami") { Email = $" {Mona.Email.ToUpperInvariant()}" };
        Slack.Accounts["U1"] = new FakeSlackAccount("A second of Huda") { Email = Huda.Email };
        Slack.Accounts["U2"] = new FakeSlackAccount("Bot") { IsBot = true };
        Slack.Accounts["U3"] = new FakeSlackAccount("Gone") { Email = gone.Email };
        Slack.Accounts["U4"] = new FakeSlackAccount("Tied") { Email = Workspace.Admin.Email };
        Slack.Accounts["U5"] = new FakeSlackAccount("The tied one's other") { Email = tied.Email };
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [HUDAS_ACCOUNT, RAMIS_ACCOUNT, "U1", "U2", "U3", "U4", "U5"]);
        Slack.Channels["C0NONE"] = new FakeSlackChannel("without a check", [MONAS_ACCOUNT]);
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        await Ties.TieAsync(new SlackTieForm { AccountId = "U4", PersonId = tied.Id }, Ct);

        UnrecognisedSlackAccounts found = await Ties.FindUnrecognisedAsync(Ct);

        Assert.Equal([("A second of Huda", null), ("Gone", null), ("rami", "Mona Al-Saud"), ("The tied one's other", null)], found.Accounts.Select(account => (account.Name, account.Suggestion?.Name)));
        Assert.Empty(found.UnreadChannels);
        Assert.Equal([Workspace.Admin.Id, Mona.Id], (await Ties.GetPeopleToTieAsync(Ct)).Select(person => person.Id).Order());
        Assert.Single(await Ties.GetAsync(Ct));
    }

    [Fact]
    public async Task An_email_two_accounts_have_suggests_nobody()
    {
        await SuggestMonaAsync();
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other") { Email = Mona.Email, IsOfOtherWorkspace = true };
        Slack.Channels[OTHER_CHANNEL] = new FakeSlackChannel("other", [OTHER_ACCOUNT]);
        await MakeAsync(OTHER_CHANNEL);

        Assert.All((await Ties.FindUnrecognisedAsync(Ct)).Accounts, account => Assert.Null(account.Suggestion));
    }

    [Fact]
    public async Task Accepting_all_ties_the_suggestions_shown_and_says_which_no_longer_held()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        TestWorkspace.Member sara = await Workspace.AddPersonAsync("Sara Nasser");
        await SuggestMonaAsync();
        Slack.Accounts["U1"] = new FakeSlackAccount("Omar") { Email = omar.Email };
        Slack.Accounts["U2"] = new FakeSlackAccount("Sara") { Email = sara.Email };
        Slack.Channels[CHANNEL] = new FakeSlackChannel("daily", [RAMIS_ACCOUNT, "U1", "U2"]);
        SlackTieForm[] shown = (await Ties.FindUnrecognisedAsync(Ct)).Accounts.Where(account => account.AccountId != "U2")
            .Select(account => new SlackTieForm { AccountId = account.AccountId, PersonId = account.Suggestion!.Id }).ToArray();
        Assert.Empty(await Ties.GetAsync(Ct));
        await LinkAsync(omar, "U0OMARSOWN");

        AcceptedSlackTies accepted = await Ties.AcceptAsync(shown, Ct);

        Assert.Equal([("rami", "Mona Al-Saud")], accepted.Ties.Select(tie => (tie.AccountName, tie.PersonName)));
        Assert.Equal(["U1"], accepted.LeftOutAccountIds);
        Assert.Equal([("", "Mona Al-Saud rami")], await ChangesOfAsync(OrganisationSetting.SlackTie));
    }

    [Fact]
    public async Task A_pair_that_no_email_suggests_is_not_accepted()
    {
        await SuggestMonaAsync();

        AcceptedSlackTies accepted = await Ties.AcceptAsync([To(Workspace.Admin)], Ct);

        Assert.Empty(accepted.Ties);
        Assert.Equal([RAMIS_ACCOUNT], accepted.LeftOutAccountIds);
    }

    [Fact]
    public async Task An_account_or_a_person_that_is_taken_is_refused()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other");
        await MakeAsync();
        await Ties.TieAsync(To(Mona), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.SlackAccountTaken, () => Ties.TieAsync(To(omar), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackAccountTaken, () => Ties.TieAsync(To(omar, HUDAS_ACCOUNT), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonHasSlackAccount, () => Ties.TieAsync(To(Mona, OTHER_ACCOUNT), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonHasSlackAccount, () => Ties.TieAsync(To(Huda, OTHER_ACCOUNT), Ct));
        Assert.Single(await Ties.GetAsync(Ct));
    }

    [Fact]
    public async Task Only_an_open_account_of_a_person_is_tied_and_only_to_an_active_person()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyChecksOff, () => Ties.TieAsync(To(Mona), Ct));
        await MakeAsync();
        Slack.Accounts["U1"] = new FakeSlackAccount("Bot") { IsBot = true };
        Slack.Accounts["U2"] = new FakeSlackAccount("Closed") { IsClosed = true };
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Gone Person");
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(gone.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackAccount, () => Ties.TieAsync(To(Mona, " "), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackAccount, () => Ties.TieAsync(To(Mona, "U1"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackAccount, () => Ties.TieAsync(To(Mona, "U2"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSlackAccount, () => Ties.TieAsync(To(Mona, "U0NOBODY"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Ties.TieAsync(To(gone), Ct));
    }

    [Fact]
    public async Task An_account_the_app_may_not_see_is_tied_under_its_Slack_id()
    {
        await MakeAsync();
        Slack.Errors["users.info"] = "user_not_visible";

        Assert.Equal(RAMIS_ACCOUNT, Assert.Single(await Ties.TieAsync(To(Mona), Ct)).AccountName);
    }

    [Theory]
    [InlineData(RAMIS_ACCOUNT, Refusal.SlackAccountTaken)]
    [InlineData(OTHER_ACCOUNT, Refusal.PersonHasSlackAccount)]
    public async Task A_tie_that_waited_for_a_persons_own_link_gives_way_to_it(string linked, Refusal expected)
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        await MakeAsync();
        long personId = linked == RAMIS_ACCOUNT ? omar.Id : Mona.Id;
        RivalChange linking = new(SLACK_HELD, async db =>
        {
            db.SlackLinks.Add(new SlackLink { PersonId = personId, SlackUserId = linked });
            await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(expected, await OutcomeAfterAsync(linking, () => Ties.TieAsync(To(Mona), Ct)));

        Assert.Empty(await Ties.GetAsync(Ct));
    }

    [Theory]
    [InlineData(RAMIS_ACCOUNT)]
    [InlineData(OTHER_ACCOUNT)]
    public async Task A_link_that_waited_for_an_admins_tie_ends_it(string linked)
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        await MakeAsync();
        TestWorkspace.Member linking = linked == RAMIS_ACCOUNT ? omar : Mona;

        Assert.Null(await OutcomeAfterAsync(TyingMona(SLACK_HELD), () => LinkAsync(linking, linked)));

        Assert.Empty(await Ties.GetAsync(Ct));
        Assert.Equal(SlackLinkState.Linked, (await LinkOf(linking).GetAsync(Ct)).State);
    }

    [Fact]
    public async Task A_person_deactivated_while_their_tie_waits_gets_none()
    {
        await MakeAsync();
        RivalChange deactivating = new(MonaHeld(), db => db.People.Where(person => person.Id == Mona.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct));

        Assert.Equal(Refusal.UnknownPerson, await OutcomeAfterAsync(deactivating, () => Ties.TieAsync(To(Mona), Ct)));

        Assert.Empty(await Ties.GetAsync(Ct));
    }

    [Fact]
    public async Task A_deactivation_that_waited_for_the_persons_tie_removes_it()
    {
        await MakeAsync();

        Assert.Null(await OutcomeAfterAsync(TyingMona(MonaHeld()), () => Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Mona.Id, Ct)));

        Assert.Empty(await Ties.GetAsync(Ct));
    }

    [Fact]
    public async Task Suggestions_accepted_while_another_admin_ties_one_leave_that_one_out()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        await SuggestMonaAsync();
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Omar") { Email = omar.Email };
        AcceptedSlackTies? accepted = null;

        await OutcomeAfterAsync(TyingMona(SLACK_HELD), async () => accepted = await Ties.AcceptAsync([To(Mona), To(omar, OTHER_ACCOUNT)], Ct));

        Assert.Equal([RAMIS_ACCOUNT], accepted!.LeftOutAccountIds);
        Assert.Equal([(RAMIS_ACCOUNT, Mona.Id), (OTHER_ACCOUNT, omar.Id)], accepted.Ties.Select(tie => (tie.AccountId, tie.PersonId)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_admins_who_tie_at_the_same_moment_leave_one_tie(bool isSameAccount)
    {
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other");
        await MakeAsync();
        SlackTieForm second = isSameAccount ? To(omar) : To(Mona, OTHER_ACCOUNT);

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Ties.TieAsync(To(Mona), Ct)), TestWorkspace.OutcomeAsync(() => TiesOf(omar).TieAsync(second, Ct)));

        Assert.Equal([null, isSameAccount ? Refusal.SlackAccountTaken : Refusal.PersonHasSlackAccount], outcomes.Order());
        Assert.Single(await Ties.GetAsync(Ct));
    }

    [Fact]
    public async Task A_persons_own_link_ends_their_tie_and_another_persons_tie_to_that_account()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonAsync("Omar Salem");
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other");
        await MakeAsync();
        await Ties.TieAsync(To(Mona), Ct);
        await Ties.TieAsync(To(omar, OTHER_ACCOUNT), Ct);

        Assert.Equal(SlackLinkState.Linked, (await LinkAsync(omar, RAMIS_ACCOUNT)).State);

        Assert.Empty(await Ties.GetAsync(Ct));
        await PassAndRunAsync(HOUR);
        Assert.Contains("Omar Salem|0|0|❌", RowsOf(Assert.Single(ReportsIn())));
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackAccountTaken, () => LinkAsync(Mona, RAMIS_ACCOUNT));
    }

    [Fact]
    public async Task Deactivating_a_person_removes_their_tie()
    {
        await MakeAsync();
        await Ties.TieAsync(To(Mona), Ct);
        IPersonService people = Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser);

        await people.DeactivateAsync(Mona.Id, Ct);
        await people.ReactivateAsync(Mona.Id, Ct);

        Assert.Empty(await Ties.GetAsync(Ct));
    }

    [Theory]
    [InlineData(FakeSlack.NEW_TOKEN, 1)]
    [InlineData(FakeSlack.OTHER_WORKSPACE_TOKEN, 0)]
    [InlineData(null, 0)]
    public async Task Only_a_new_token_of_the_same_Slack_workspace_keeps_the_ties(string? token, int kept)
    {
        await MakeAsync();
        await Ties.TieAsync(To(Mona), Ct);

        await (token is null ? Connection.DisconnectAsync(Ct) : Connection.SaveKeysAsync(Keys(token), Ct));

        Assert.Equal(kept, (await Ties.GetAsync(Ct)).Count);
        Assert.Equal(2 - kept, (await ChangesOfAsync(OrganisationSetting.SlackTie)).Count);
    }

    [Fact]
    public async Task Turning_Daily_checks_off_keeps_the_ties_which_can_still_be_removed()
    {
        await MakeAsync();
        await Ties.TieAsync(To(Mona), Ct);
        await Checks.TurnAsync(false, Ct);

        SlackTieView tie = Assert.Single(await Ties.GetAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyChecksOff, () => Ties.FindUnrecognisedAsync(Ct));
        Assert.Empty(await Ties.RemoveAsync(tie.Id, Ct));
    }

    [Fact]
    public async Task Emails_read_from_Slack_are_neither_stored_nor_logged()
    {
        const string email = "only-slack-knows@alnoor.example";
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real", "rami") { Email = email };
        await MakeAsync();

        await Ties.FindUnrecognisedAsync(Ct);
        await Ties.TieAsync(To(Mona), Ct);
        await PassAndRunAsync(HOUR);

        await using HasanaDbContext db = Workspace.OpenDatabase();
        SlackTie tie = await db.SlackTies.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((RAMIS_ACCOUNT, "rami"), (tie.SlackUserId, tie.AccountName));
        Assert.False(await db.OrganisationSettingChanges.AnyAsync(change => change.To.Contains(email) || change.From.Contains(email), Ct));
        Assert.False(Workspace.Server.Log.Has(email));
    }

    [Fact]
    public async Task Emails_read_to_accept_suggestions_are_neither_stored_nor_logged()
    {
        const string unknown = "only-slack-knows@alnoor.example";
        string monas = Mona.Email.ToUpperInvariant();
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real", "rami") { Email = monas };
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other") { Email = unknown };
        await MakeAsync();

        AcceptedSlackTies accepted = await Ties.AcceptAsync([To(Mona), To(Workspace.Admin, OTHER_ACCOUNT)], Ct);

        Assert.Equal("rami", Assert.Single(accepted.Ties).AccountName);
        Assert.Equal([OTHER_ACCOUNT], accepted.LeftOutAccountIds);
        Assert.Equal([("", "Mona Al-Saud rami")], await ChangesOfAsync(OrganisationSetting.SlackTie));
        Assert.All([unknown, monas, Mona.Email], email => Assert.False(Workspace.Server.Log.Has(email)));
    }

    [Fact]
    public async Task Without_the_email_permission_nobody_is_suggested_and_tying_by_hand_works()
    {
        await SuggestMonaAsync();
        Slack.Permissions = ["chat:write", "channels:read", "groups:read", "users:read"];

        Assert.Equal(["users:read.email"], await Checks.FindMissingPermissionsAsync(Ct));
        Assert.Null(Assert.Single((await Ties.FindUnrecognisedAsync(Ct)).Accounts).Suggestion);
        Assert.Single(await Ties.TieAsync(To(Mona), Ct));
        await PassAndRunAsync(HOUR);
        Assert.Contains("Mona Al-Saud|0|0|❌", RowsOf(Assert.Single(ReportsIn())));
    }

    [Fact]
    public async Task A_channel_Slack_refuses_is_named_and_the_others_are_still_read()
    {
        Slack.Accounts[OTHER_ACCOUNT] = new FakeSlackAccount("Other");
        Slack.Channels[OTHER_CHANNEL] = new FakeSlackChannel("other", [OTHER_ACCOUNT]);
        await MakeAsync();
        await MakeAsync(OTHER_CHANNEL);
        (Slack.RefusedChannel, Slack.Errors["conversations.members"]) = (CHANNEL, "not_in_channel");

        UnrecognisedSlackAccounts found = await Ties.FindUnrecognisedAsync(Ct);

        Assert.Equal(["Other"], found.Accounts.Select(account => account.Name));
        Assert.Equal(["daily"], found.UnreadChannels);
    }

    [Theory]
    [InlineData("internal_error", Refusal.SlackUnreachable)]
    [InlineData("token_revoked", Refusal.SlackNotWorking)]
    public async Task A_Slack_that_does_not_tell_who_is_there_is_told(string error, Refusal expected)
    {
        await MakeAsync();
        Slack.Errors["conversations.members"] = error;

        await TestWorkspace.AssertRefusedAsync(expected, () => Ties.FindUnrecognisedAsync(Ct));
    }

    private static SlackTieForm To(TestWorkspace.Member member, string account = RAMIS_ACCOUNT) => new() { AccountId = account, PersonId = member.Id };

    private ISlackTieService TiesOf(TestWorkspace.Member member) => Workspace.Server.Api<ISlackTieService>(member.Browser);

    /// <summary>What a change of Mona holds.</summary>
    private FormattableString MonaHeld() => $"SELECT 1 FROM people WHERE id = {Mona.Id} FOR UPDATE";

    /// <summary>Another admin's tie of Rami's account to Mona, which locks <paramref name="holding" /> first.</summary>
    private RivalChange TyingMona(FormattableString holding) => new(holding, async db =>
    {
        db.SlackTies.Add(new SlackTie { PersonId = Mona.Id, SlackUserId = RAMIS_ACCOUNT, AccountName = "rami" });
        await db.SaveChangesAsync(Ct);
    });

    /// <summary>What <paramref name="change" /> is refused with after it waited for <paramref name="rival" />; null when it was accepted.</summary>
    private async Task<Refusal?> OutcomeAfterAsync(RivalChange rival, Func<Task> change)
    {
        Refusal? outcome = null;
        await rival.GoFirstAsync(Workspace.Server, async () => outcome = await TestWorkspace.OutcomeAsync(change));
        return outcome;
    }

    /// <summary>Makes a check whose one unrecognised member has Mona's email in Slack.</summary>
    private async Task SuggestMonaAsync()
    {
        Slack.Accounts[RAMIS_ACCOUNT] = new FakeSlackAccount("Rami Real", "rami") { Email = Mona.Email };
        await MakeAsync();
    }
}
