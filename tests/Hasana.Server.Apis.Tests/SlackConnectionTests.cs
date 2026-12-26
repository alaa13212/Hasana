using System.Text.Json.Nodes;
using System.Web;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class SlackConnectionTests(PostgresContainer postgres) : SlackTestsBase(postgres)
{
    [Fact]
    public async Task The_manifest_names_the_installs_own_address_and_asks_for_no_more_than_writing()
    {
        SlackManifest manifest = (await Connection.GetSettingsAsync(Ct)).Manifest!;

        JsonNode oauth = JsonNode.Parse(manifest.Json)!["oauth_config"]!;
        Assert.Equal("https://hasana.example/notice-channels", Assert.Single(oauth["redirect_urls"]!.AsArray())!.GetValue<string>());
        Assert.Equal("chat:write", Assert.Single(oauth["scopes"]!["bot"]!.AsArray())!.GetValue<string>());
        Assert.StartsWith("https://api.slack.com/apps?", manifest.CreateAddress, StringComparison.Ordinal);
        Assert.Equal(manifest.Json, HttpUtility.ParseQueryString(new Uri(manifest.CreateAddress).Query)["manifest_json"]);
    }

    [Fact]
    public async Task A_workspace_admin_connects_with_keys_that_are_stored_encrypted_and_listed_without_them()
    {
        SlackSettings saved = await Connection.SaveKeysAsync(Keys(), Ct);

        Assert.Equal(new ConnectedSlack(FakeSlack.WORKSPACE_NAME, null), saved.Connection);
        Assert.Equal(saved, await Connection.GetSettingsAsync(Ct));
        await using HasanaDbContext db = Workspace.OpenDatabase();
        SlackConnection stored = await db.SlackConnections.SingleAsync(Ct);
        Assert.DoesNotContain(FakeSlack.TOKEN, stored.EncryptedToken, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeSlack.CLIENT_SECRET, stored.EncryptedClientSecret, StringComparison.Ordinal);
        SettingChange change = Assert.Single(await ChangesAsync());
        Assert.Equal(OrganisationSetting.SlackConnection, change.Setting);
        Assert.DoesNotContain(change.From.Concat(change.To), value => value.Contains("xoxb", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("xoxb-unknown", FakeSlack.CLIENT_ID, FakeSlack.CLIENT_SECRET, Refusal.SlackTokenRefused)]
    [InlineData(FakeSlack.PERSONS_TOKEN, FakeSlack.CLIENT_ID, FakeSlack.CLIENT_SECRET, Refusal.NotSlackBotToken)]
    [InlineData(FakeSlack.TOKEN, "99.99", FakeSlack.CLIENT_SECRET, Refusal.SlackClientRefused)]
    [InlineData(FakeSlack.TOKEN, FakeSlack.CLIENT_ID, "another", Refusal.SlackClientRefused)]
    [InlineData(" ", FakeSlack.CLIENT_ID, FakeSlack.CLIENT_SECRET, Refusal.MissingSlackToken)]
    [InlineData(FakeSlack.TOKEN, " ", FakeSlack.CLIENT_SECRET, Refusal.MissingSlackClientId)]
    [InlineData(FakeSlack.TOKEN, FakeSlack.CLIENT_ID, " ", Refusal.MissingSlackClientSecret)]
    public async Task Keys_Slack_does_not_accept_are_refused_and_change_nothing(string token, string clientId, string secret, Refusal expected)
    {
        await TestWorkspace.AssertRefusedAsync(expected, () => Connection.SaveKeysAsync(new SlackKeysForm { BotToken = token, ClientId = clientId, ClientSecret = secret }, Ct));

        Assert.Null((await Connection.GetSettingsAsync(Ct)).Connection);
    }

    [Fact]
    public async Task Keys_cannot_be_saved_while_Slack_gives_no_clear_answer()
    {
        Slack.IsDown = true;

        await TestWorkspace.AssertRefusedAsync(Refusal.SlackUnreachable, () => Connection.SaveKeysAsync(Keys(), Ct));
    }

    [Fact]
    public Task An_install_without_an_https_address_has_no_manifest_and_connects_no_Slack() => AtAddressAsync("http://localhost:8080", async () =>
    {
        Assert.Null((await Connection.GetSettingsAsync(Ct)).Manifest);
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackNeedsHttps, () => Connection.SaveKeysAsync(Keys(), Ct));
    });

    [Fact]
    public async Task Only_a_workspace_admin_reads_saves_or_deletes_the_connection()
    {
        ISlackConnectionService hudas = Workspace.Server.Api<ISlackConnectionService>(Huda.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => hudas.GetSettingsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => hudas.SaveKeysAsync(Keys(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => hudas.DisconnectAsync(Ct));
    }

    [Fact]
    public async Task Disconnecting_deletes_the_keys_every_link_and_what_waits_and_is_listed()
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);

        Assert.Null((await Connection.DisconnectAsync(Ct)).Connection);
        Assert.Equal(SlackLinkView.NOT_CONNECTED, await LinkOf(Huda).GetAsync(Ct));
        Assert.All(await HudaChoices.GetAsync(Ct), choice => Assert.Null(choice.IsSlackOn));
        await Connection.SaveKeysAsync(Keys(), Ct);
        await PassAsync(MINUTE);

        Assert.Equal(SlackLinkState.None, (await LinkOf(Huda).GetAsync(Ct)).State);
        Assert.Equal(0, Slack.Asked);
        Assert.Equal(3, (await ChangesAsync()).Count(change => change.Setting == OrganisationSetting.SlackConnection));
    }

    [Theory]
    [InlineData(FakeSlack.NEW_TOKEN, SlackLinkState.Linked)]
    [InlineData(FakeSlack.OTHER_WORKSPACE_TOKEN, SlackLinkState.None)]
    public async Task A_new_token_of_the_same_Slack_workspace_keeps_every_link_and_one_of_another_deletes_them(string token, SlackLinkState after)
    {
        await ConnectAsync();

        await Connection.SaveKeysAsync(Keys(token), Ct);

        Assert.Equal(after, (await LinkOf(Huda).GetAsync(Ct)).State);
    }

    [Fact]
    public async Task Slack_choices_appear_once_it_is_connected_with_the_same_starts_as_push()
    {
        Assert.All(await HudaChoices.GetAsync(Ct), choice => Assert.Null(choice.IsSlackOn));
        await Connection.SaveKeysAsync(Keys(), Ct);
        Assert.All(await HudaChoices.GetAsync(Ct), choice => Assert.Equal(choice.IsPushOn, choice.IsSlackOn));

        await ChooseInSlackAsync(NoticeTopic.Mentions, false);

        Assert.Equal((true, false), (await HudaChoices.GetAsync(Ct)).Where(choice => choice.Topic == NoticeTopic.Mentions).Select(choice => (choice.IsPushOn, choice.IsSlackOn!.Value)).Single());
    }

    private Task<IReadOnlyList<SettingChange>> ChangesAsync() => Workspace.Server.Api<IOrganisationSettingsService>(Workspace.Admin.Browser).GetChangesAsync(Ct);
}
