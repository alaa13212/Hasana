using System.Text.Json.Nodes;
using Hasana.Application.Forms;
using Hasana.Application.Inbox;
using Hasana.Application.Push;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a message that leaves Hasana says of Outside requests.</summary>
[Collection<OrganisationTests>]
public sealed class OutsideMessageTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private const string DINAS_ACCOUNT = "U0DINA";
    private const string NAMING_THE_FORM = "2 requests from outside through \u2068Banner request\u2069";

    [Theory]
    [InlineData(ItemVisibility.Public, NAMING_THE_FORM)]
    [InlineData(ItemVisibility.Private, "Outside sent 2 tasks to \u2068Art\u2069's Intake")]
    public async Task Slack_names_a_form_unless_its_project_is_Private_and_push_always_does(ItemVisibility visibility, string inSlack)
    {
        using FakePushDevice phone = new();
        await Cast.Workspace.Server.Api<IPushDeviceService>(Cast.Dina.Browser).TurnOnAsync(phone.Form, Ct);
        await LinkDinaToSlackAsync();
        long project = await Cast.Mona.CreateProjectAsync("Launch", (Cast.ArtId, visibility));
        long form = await OpenToAnyoneAsync(projectId: project);
        await Forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = form, IsOffered = true }, Ct);
        await SendAsync(form);
        await SendAsync(form);

        for (int minute = 0; minute < 2; minute++)
        {
            Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
            await Cast.Workspace.Server.SendDueNoticesAsync();
        }

        JsonObject pushed = Assert.Single(Cast.Workspace.Server.Push.MessagesOf(phone));
        Assert.Equal(NAMING_THE_FORM, pushed["title"]!.GetValue<string>());
        string text = Assert.Single(Cast.Workspace.Server.Slack.TextsTo(DINAS_ACCOUNT));
        Assert.Equal(inSlack, text.Split('\n')[0]);
        InboxItemView item = (await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct))[0];
        Assert.Equal("Banner request", item.Group!.Subject);
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartOnHttpsAsync(Postgres);

    private async Task LinkDinaToSlackAsync()
    {
        SlackKeysForm keys = new() { BotToken = FakeSlack.TOKEN, ClientId = FakeSlack.CLIENT_ID, ClientSecret = FakeSlack.CLIENT_SECRET };
        await Cast.Workspace.Server.Api<ISlackConnectionService>(Cast.Workspace.Admin.Browser).SaveKeysAsync(keys, Ct);
        ISlackLinkService link = Cast.Workspace.Server.Api<ISlackLinkService>(Cast.Dina.Browser);
        (string code, string state) = Cast.Workspace.Server.Slack.SignInAt((await link.StartAsync(Ct)).Address, DINAS_ACCOUNT);
        await link.CompleteAsync(new SlackSignInAnswer { Code = code, State = state }, Ct);
    }
}
