using Hasana.Application.Inbox;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Apis.Tests;

/// <summary>As <see cref="PushTestsBase" />, with Slack to connect to.</summary>
public abstract class SlackTestsBase(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private protected const string HUDAS_ACCOUNT = "U0HUDA";
    private protected const string MONAS_ACCOUNT = "U0MONA";

    private protected FakeSlack Slack => Workspace.Server.Slack;

    private protected ISlackConnectionService Connection => Workspace.Server.Api<ISlackConnectionService>(Workspace.Admin.Browser);

    private protected static SlackKeysForm Keys(string token = FakeSlack.TOKEN) => new() { BotToken = $" {token} ", ClientId = FakeSlack.CLIENT_ID, ClientSecret = FakeSlack.CLIENT_SECRET };

    private protected ISlackLinkService LinkOf(TestWorkspace.Member member) => Workspace.Server.Api<ISlackLinkService>(member.Browser);

    private protected async Task<SlackLinkView> LinkAsync(TestWorkspace.Member member, string account)
    {
        (string code, string state) = Slack.SignInAt((await LinkOf(member).StartAsync(Ct)).Address, account);
        return await LinkOf(member).CompleteAsync(new SlackSignInAnswer { Code = code, State = state }, Ct);
    }

    /// <summary>Connects Slack and links Huda to her account there.</summary>
    private protected async Task ConnectAsync()
    {
        await Connection.SaveKeysAsync(Keys(), Ct);
        await LinkAsync(Huda, HUDAS_ACCOUNT);
    }

    private protected Task ChooseInSlackAsync(NoticeTopic topic, bool isOn) => HudaChoices.SetAsync(new NoticeChoiceForm { Channel = NoticeChannel.Slack, Topic = topic, IsOn = isOn }, Ct);

    /// <summary>The messages in Slack to Huda, without the marks that keep names apart from the words around them.</summary>
    private protected IReadOnlyList<string> TextsToHuda() => Slack.TextsTo(HUDAS_ACCOUNT).Select(Plain).ToList();

    /// <summary>The kinds of the notices in <paramref name="member" />'s Activity, newest first.</summary>
    private protected async Task<IReadOnlyList<NoticeKind>> ActivityOfAsync(TestWorkspace.Member member) =>
        (await Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Select(item => item.Kind).ToList();
}
