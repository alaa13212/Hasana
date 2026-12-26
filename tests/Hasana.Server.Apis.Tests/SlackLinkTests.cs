using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class SlackLinkTests(PostgresContainer postgres) : SlackTestsBase(postgres)
{
    [Fact]
    public async Task A_person_links_by_signing_in_once_and_nobody_unlinked_gets_a_message()
    {
        Assert.Equal(SlackLinkView.NOT_CONNECTED, await LinkOf(Huda).GetAsync(Ct));
        await Connection.SaveKeysAsync(Keys(), Ct);
        Assert.Equal(SlackLinkState.None, (await LinkOf(Huda).GetAsync(Ct)).State);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        Assert.Equal(0, Slack.Asked);

        SlackLinkView linked = await LinkAsync(Huda, HUDAS_ACCOUNT);

        Assert.Equal(new SlackLinkView(FakeSlack.WORKSPACE_NAME, SlackLinkState.Linked, null), linked);
        Assert.Equal(linked, await LinkOf(Huda).GetAsync(Ct));
        Assert.Equal(SlackLinkState.None, (await LinkOf(Mona).GetAsync(Ct)).State);
    }

    [Fact]
    public async Task A_Slack_account_someone_else_uses_is_refused_until_they_let_it_go()
    {
        await ConnectAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackAccountTaken, () => LinkAsync(Mona, HUDAS_ACCOUNT));

        Assert.Equal(SlackLinkState.None, (await LinkOf(Huda).RemoveAsync(Ct)).State);

        Assert.Equal(SlackLinkState.Linked, (await LinkAsync(Mona, HUDAS_ACCOUNT)).State);
    }

    [Fact]
    public async Task Of_two_people_linking_one_account_at_once_one_is_refused()
    {
        await Connection.SaveKeysAsync(Keys(), Ct);

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => LinkAsync(Mona, HUDAS_ACCOUNT)), TestWorkspace.OutcomeAsync(() => LinkAsync(Huda, HUDAS_ACCOUNT)));

        Assert.Equal([null, Refusal.SlackAccountTaken], outcomes.Order());
    }

    [Fact]
    public async Task Linking_again_moves_a_person_to_the_account_they_signed_in_with()
    {
        await ConnectAsync();
        await LinkAsync(Huda, "U0HUDATWO");
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);

        Assert.Empty(TextsToHuda());
        Assert.Single(Slack.TextsTo("U0HUDATWO"));
    }

    [Fact]
    public async Task A_sign_in_that_is_another_persons_too_old_or_not_Slacks_is_refused()
    {
        await Connection.SaveKeysAsync(Keys(), Ct);
        (string code, string state) = Slack.SignInAt((await LinkOf(Mona).StartAsync(Ct)).Address, HUDAS_ACCOUNT);
        await AssertFailedAsync(code, state);
        await AssertFailedAsync(code, "made up");
        await AssertFailedAsync(string.Empty, state);

        (_, string own) = Slack.SignInAt((await LinkOf(Huda).StartAsync(Ct)).Address, HUDAS_ACCOUNT);
        await AssertFailedAsync("made up", own);
        await AssertFailedAsync(code, own);

        (string late, string old) = Slack.SignInAt((await LinkOf(Huda).StartAsync(Ct)).Address, HUDAS_ACCOUNT);
        Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(15));
        await AssertFailedAsync(late, old);

        Assert.Equal(SlackLinkState.None, (await LinkOf(Huda).GetAsync(Ct)).State);
    }

    [Fact]
    public async Task An_account_of_another_Slack_workspace_is_refused()
    {
        await Connection.SaveKeysAsync(Keys(), Ct);
        Slack.SignInWorkspace = FakeSlack.OTHER_WORKSPACE;

        await TestWorkspace.AssertRefusedAsync(Refusal.OtherSlackWorkspace, () => LinkAsync(Huda, HUDAS_ACCOUNT));
    }

    [Fact]
    public async Task Linking_needs_a_connection_an_https_address_and_Slack_messages_on_and_says_what_is_missing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackNotConnected, () => LinkOf(Huda).StartAsync(Ct));
        await Connection.SaveKeysAsync(Keys(), Ct);

        await AtAddressAsync("http://localhost:8080", async () =>
        {
            Assert.Equal(SlackObstacle.NeedsHttps, (await LinkOf(Huda).GetAsync(Ct)).Obstacle);
            await TestWorkspace.AssertRefusedAsync(Refusal.SlackNeedsHttps, () => LinkOf(Huda).StartAsync(Ct));
        });
        await ChangeSettingsAsync(form => form.IsSlackOn = false);

        Assert.Equal(SlackObstacle.TurnedOff, (await LinkOf(Huda).GetAsync(Ct)).Obstacle);
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackTurnedOff, () => LinkOf(Huda).StartAsync(Ct));
    }

    [Fact]
    public async Task Disconnecting_while_a_person_signs_in_leaves_no_link()
    {
        await Connection.SaveKeysAsync(Keys(), Ct);
        (string code, string state) = Slack.SignInAt((await LinkOf(Huda).StartAsync(Ct)).Address, HUDAS_ACCOUNT);

        await Task.WhenAll(TestWorkspace.OutcomeAsync(() => LinkOf(Huda).CompleteAsync(new SlackSignInAnswer { Code = code, State = state }, Ct)), Connection.DisconnectAsync(Ct));

        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.False(await db.SlackLinks.AnyAsync(Ct));
    }

    [Fact]
    public async Task Deactivation_deletes_the_link_and_keeps_the_choices()
    {
        await ConnectAsync();
        await ChooseInSlackAsync(NoticeTopic.Mentions, false);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Huda.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, (DateTimeOffset?)null), Ct);

        TestWorkspace.Member returned = Huda with { Browser = Workspace.Server.CreateSessionBrowser(Huda.Id) };

        Assert.Equal(SlackLinkState.None, (await LinkOf(returned).GetAsync(Ct)).State);
        Assert.False((await Workspace.Server.Api<INoticeChoiceService>(returned.Browser).GetAsync(Ct)).Single(choice => choice.Topic == NoticeTopic.Mentions).IsSlackOn);
    }

    private Task AssertFailedAsync(string code, string state) =>
        TestWorkspace.AssertRefusedAsync(Refusal.SlackSignInFailed, () => LinkOf(Huda).CompleteAsync(new SlackSignInAnswer { Code = code, State = state }, Ct));
}
