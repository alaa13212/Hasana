using System.Net;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Slack;
using Hasana.Domain.Inbox;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class SlackTroubleTests(PostgresContainer postgres) : SlackTestsBase(postgres)
{
    [Fact]
    public async Task About_one_message_a_second_goes_to_a_person()
    {
        await ConnectAsync();
        await MentionInTasksAsync(3);

        await PassAsync(MINUTE);
        await Workspace.Server.SendDueNoticesAsync();
        Assert.Single(Slack.Messages);
        await PassAsync(SECOND);
        Assert.Equal(2, Slack.Messages.Count);
        await PassAsync(SECOND);

        Assert.Equal(3, Slack.Messages.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task The_wait_Slack_asks_for_is_kept(HttpStatusCode status)
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        (Slack.Status, Slack.RetryAfter) = (status, TimeSpan.FromMinutes(20));
        await PassAsync(MINUTE);
        Slack.Status = null;

        await PassAsync(TimeSpan.FromMinutes(20) - SECOND);
        Assert.Equal(1, Slack.Asked);
        await PassAsync(SECOND);

        Assert.Single(TextsToHuda());
    }

    [Fact]
    public async Task Trouble_is_tried_again_for_up_to_an_hour_then_dropped_while_the_Inbox_keeps_the_notice()
    {
        await ConnectAsync();
        Slack.Error = "internal_error";
        await Mona.AssignAsync(TaskId, Huda.Id);
        for (int minute = 0; minute < 62; minute++)
            await PassAsync(MINUTE);

        int asked = Slack.Asked;
        Slack.Error = null;
        await PassAsync(TimeSpan.FromHours(1));

        Assert.InRange(asked, 3, 62);
        Assert.Equal(asked, Slack.Asked);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Theory]
    [InlineData("invalid_auth", SlackProblem.TokenInvalid)]
    [InlineData("token_revoked", SlackProblem.TokenRevoked)]
    [InlineData("missing_scope", SlackProblem.ScopeMissing)]
    [InlineData("access_denied", SlackProblem.AppRestricted)]
    [InlineData("restricted_action", SlackProblem.AppRestricted)]
    [InlineData("messages_tab_disabled", SlackProblem.MessagesTabOff)]
    public async Task A_refused_token_stops_everyones_messages_and_tells_workspace_admins_once(string error, SlackProblem problem)
    {
        using FakePushDevice phone = new();
        TestWorkspace.Member omar = await Workspace.AddAdminAsync("Omar Salem");
        await ConnectAsync();
        await LinkAsync(omar, "U0OMAR");
        await PushOf(omar).TurnOnAsync(phone.Form, Ct);
        await Workspace.Server.Api<INoticeChoiceService>(omar.Browser).SetAsync(new NoticeChoiceForm { Channel = NoticeChannel.Push, Topic = NoticeTopic.RestOfActivity, IsOn = true }, Ct);
        await Workspace.Server.Api<INoticeChoiceService>(omar.Browser).SetAsync(new NoticeChoiceForm { Channel = NoticeChannel.Slack, Topic = NoticeTopic.RestOfActivity, IsOn = true }, Ct);
        await MentionInTasksAsync(2);
        Slack.Error = error;
        await PassAsync(MINUTE);
        await MentionInTasksAsync(1);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.Equal(1, Slack.Asked);
        Assert.Equal(problem, (await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Equal(SlackObstacle.NotWorking, (await LinkOf(Huda).GetAsync(Ct)).Obstacle);
        await TestWorkspace.AssertRefusedAsync(Refusal.SlackNotWorking, () => LinkOf(Mona).StartAsync(Ct));
        Assert.Equal([NoticeKind.SlackRefused], await ActivityOfAsync(Workspace.Admin));
        Assert.Equal([NoticeKind.SlackRefused], await ActivityOfAsync(omar));
        Assert.DoesNotContain(NoticeKind.SlackRefused, await ActivityOfAsync(Huda));
        Assert.StartsWith("Hasana’s connection to Slack no longer works", Of(Assert.Single(Service.MessagesOf(phone)), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_the_repair_only_new_notices_go_out_and_a_new_failure_tells_again()
    {
        await ConnectAsync();
        await MentionInTasksAsync(2);
        Slack.Error = "token_revoked";
        await PassAsync(MINUTE);
        await MentionInTasksAsync(1);
        Slack.Error = null;

        Assert.Null((await Connection.SaveKeysAsync(Keys(FakeSlack.NEW_TOKEN), Ct)).Connection!.Problem);
        await PassAsync(MINUTE);
        Assert.Empty(Slack.Messages);
        await MentionHudaAsync("after the repair");
        await PassAsync(MINUTE);
        Assert.Contains("after the repair", Assert.Single(TextsToHuda()), StringComparison.Ordinal);

        Slack.Error = "token_revoked";
        await MentionInTasksAsync(1);
        await PassAsync(MINUTE);
        Assert.Equal([NoticeKind.SlackRefused, NoticeKind.SlackRefused], await ActivityOfAsync(Workspace.Admin));
    }

    [Fact]
    public async Task A_refusal_of_the_old_token_that_comes_after_the_repair_leaves_the_repaired_connection_working()
    {
        await ConnectAsync();
        await Mona.AssignAsync(TaskId, Huda.Id);
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (Slack.HeldUntil, Slack.Error) = (released.Task, "token_revoked");
        Workspace.Server.Clock.Advance(MINUTE);
        Task sending = Workspace.Server.SendDueNoticesAsync();
        while (Slack.Asked == 0)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);

        await Connection.SaveKeysAsync(Keys(FakeSlack.NEW_TOKEN), Ct);
        released.SetResult();
        await sending;
        (Slack.HeldUntil, Slack.Error) = (null, null);

        Assert.Null((await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Empty(await ActivityOfAsync(Workspace.Admin));
        await MentionHudaAsync("after the repair");
        await PassAsync(MINUTE);
        Assert.Contains("after the repair", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("channel_not_found")]
    [InlineData("user_disabled")]
    public async Task One_persons_refused_link_stops_only_theirs_and_tells_them_once(string error)
    {
        await ConnectAsync();
        await LinkAsync(Mona, MONAS_ACCOUNT);
        await ChooseInSlackAsync(NoticeTopic.RestOfActivity, true);
        await ChooseAsync(NoticeTopic.RestOfActivity, true);
        (Slack.Error, Slack.RefusedAccount) = (error, HUDAS_ACCOUNT);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await Huda.AssignAsync(await Huda.QuickAddAsync(ProjectId, "Ink the hero"), Mona.Id);
        await PassAsync(MINUTE);
        await MentionInTasksAsync(1);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.Equal(2, Slack.Asked);
        Assert.Single(Slack.TextsTo(MONAS_ACCOUNT));
        Assert.Equal((SlackLinkState.Refused, null), ((await LinkOf(Huda).GetAsync(Ct)).State, (await LinkOf(Huda).GetAsync(Ct)).Obstacle));
        Assert.Single(await ActivityOfAsync(Huda), NoticeKind.SlackLinkRefused);
        Assert.Empty(await ActivityOfAsync(Workspace.Admin));
        Assert.Single(Service.MessagesOf(Phone), message => Of(message, "title").StartsWith("Slack refuses messages to your account", StringComparison.Ordinal));

        Slack.Error = null;
        Assert.Equal(SlackLinkState.Linked, (await LinkAsync(Huda, HUDAS_ACCOUNT)).State);
        await PassAsync(MINUTE);
        Assert.Empty(TextsToHuda());
        await MentionHudaAsync("after the repair");
        await PassAsync(MINUTE);
        Assert.Contains("after the repair", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_other_refusal_drops_only_that_message()
    {
        await ConnectAsync();
        Slack.Error = "msg_too_long";
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        Slack.Error = null;
        await PassAsync(TimeSpan.FromHours(1));
        await MentionHudaAsync("next");
        await PassAsync(MINUTE);

        Assert.Contains("next", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_that_can_no_longer_be_read_stops_messages_as_a_refused_one_does()
    {
        await ConnectAsync();
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.SlackConnections.ExecuteUpdateAsync(set => set.SetProperty(connection => connection.EncryptedToken, "AAAA"), Ct);
        await Mona.AssignAsync(TaskId, Huda.Id);

        await PassAsync(MINUTE);

        Assert.Equal(0, Slack.Asked);
        Assert.Equal(SlackProblem.TokenUnreadable, (await Connection.GetSettingsAsync(Ct)).Connection!.Problem);
        Assert.Equal([NoticeKind.SlackRefused], await ActivityOfAsync(Workspace.Admin));
    }

    [Fact]
    public async Task A_Slack_that_never_answers_holds_up_no_save_no_push_and_no_other_persons_message()
    {
        await ConnectAsync();
        await LinkAsync(Mona, MONAS_ACCOUNT);
        await Huda.AssignAsync(await Huda.QuickAddAsync(ProjectId, "Ink the hero"), Mona.Id);
        await Mona.AssignAsync(TaskId, Huda.Id);
        (Slack.IsSilent, Slack.AnsweredAccount) = (true, MONAS_ACCOUNT);
        Workspace.Server.Clock.Advance(MINUTE);
        Task sending = Workspace.Server.SendDueNoticesAsync();

        while (Slack.TextsTo(MONAS_ACCOUNT).Count == 0 || Service.MessagesOf(Phone).Count == 0 || Slack.Asked < 2)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);

        await Mona.RenameAsync(TaskId, "Sketch the villain");
        await LinkOf(Mona).RemoveAsync(Ct);
        Assert.False(sending.IsCompleted);
        Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
        await sending;
        Slack.IsSilent = false;
        await PassAsync(MINUTE);

        Assert.Contains("Sketch the villain", Assert.Single(TextsToHuda()), StringComparison.Ordinal);
    }

    /// <summary>Has Mona mention Huda in as many new tasks as <paramref name="count" />.</summary>
    private async Task MentionInTasksAsync(int count)
    {
        for (int task = 0; task < count; task++)
            await MentionHudaAsync("Look", await Mona.QuickAddAsync(ProjectId, $"Sketch {task}"));
    }
}
