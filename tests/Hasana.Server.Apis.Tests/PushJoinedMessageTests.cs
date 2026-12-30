using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class PushJoinedMessageTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    [Theory]
    [InlineData("en", "and 2 more about this task")]
    [InlineData("ar", "وإشعاران آخران عن هذه المهمة")]
    public async Task Notices_about_one_task_that_wait_go_as_one_message_led_by_what_asks_most(string language, string more)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        await MentionHudaAsync("first words");
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = TaskId, Question = "Which blue?", DeciderId = Huda.Id }, Ct);
        await PassAsync(MINUTE / 2);
        await Mona.AssignAsync(TaskId, Huda.Id);

        await PassAsync(MINUTE / 2);
        await PassAsync(MINUTE);

        InboxItemView decision = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        InboxItemView assigned = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        InboxItemView mention = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal((decision.Text, $"{more}\nWhich blue?"), (Of(message, "title"), Of(message, "body")));
        string url = Of(message, "url");
        Assert.StartsWith($"/inbox?view=all&item={decision.Id}&with=", url, StringComparison.Ordinal);
        Assert.Equal([mention.Id, assigned.Id], url.Split("&with=").Skip(1).Select(long.Parse).Order());
    }

    [Fact]
    public async Task What_was_seen_turned_off_or_no_longer_waits_is_not_counted()
    {
        await Mona.AssignAsync(TaskId, Huda.Id);
        await HudaInbox.MarkSeenAsync(Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id, Ct);
        await MentionHudaAsync("the older");
        await PassAsync(SECOND);
        await MentionHudaAsync("the newer");
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = TaskId, Question = "Which blue?", DeciderId = Huda.Id }, Ct);
        await ChooseAsync(NoticeTopic.ReviewsForMe, false);

        await PassAsync(MINUTE);

        string[] body = Of(Assert.Single(Service.MessagesOf(Phone)), "body").Split('\n');
        Assert.Equal("and 1 more about this task", body[0]);
        Assert.StartsWith("the newer", body[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true, "Sara Nasser approved Sketch the hero")]
    [InlineData(true, false, "Sara Nasser gave your task Sketch the hero to Mona Al-Saud")]
    [InlineData(false, true, "Sara Nasser approved Sketch the hero")]
    [InlineData(false, false, "Sara Nasser sent your task Sketch the hero to Art")]
    public async Task An_approval_that_returns_the_task_tells_its_assignee_who_has_it_now_behind_the_verdict(bool isGiverThere, bool isVerdictWanted, string title)
    {
        await ChooseAsync(NoticeTopic.RestOfActivity, true);
        await ChooseAsync(NoticeTopic.WaitingOnOthers, isVerdictWanted);
        await HandToHudaAsync();
        TestWorkspace.Member sara = await Workspace.AddPersonToAsync("Sara Nasser", (ArtId, TeamRole.Member));
        await Huda.RequestApprovalAsync(TaskId, sara);
        await PassAsync(MINUTE);
        int before = Service.MessagesOf(Phone).Count;
        if (!isGiverThere)
        {
            await using HasanaDbContext db = Workspace.OpenDatabase();
            await db.TeamMemberships.Where(seat => seat.PersonId == Mona.Id).ExecuteDeleteAsync(Ct);
        }

        await sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = TaskId, DeliverableId = await sara.FirstDeliverableIdAsync(TaskId), Round = 1, Verdict = Verdict.Approve }, Ct);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone).Skip(before));
        Assert.Equal(title, Plain(Of(message, "title")));
    }

    [Fact]
    public async Task A_comment_deleted_before_it_was_sent_does_not_send_the_one_before_it_again()
    {
        await Workspace.Server.Api<IFollowerService>(Huda.Browser).FollowTaskAsync(TaskId, Ct);
        await MonaComments.AddCommentAsync(new NewCommentForm { TaskId = TaskId, Body = "Please check" }, Ct);
        await PassAsync(MINUTE);
        long oops = await MonaComments.AddCommentAsync(new NewCommentForm { TaskId = TaskId, Body = "Oops" }, Ct);
        await MonaComments.DeleteCommentAsync(oops, Ct);

        await PassAsync(MINUTE);

        Assert.StartsWith("Please check", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
        Assert.True(Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).IsNew);
    }

    [Fact]
    public async Task A_mention_in_the_context_of_a_Decision_request_quotes_the_context_though_who_wrote_it_answered_since()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Haddad", (ArtId, TeamRole.Member));
        TestWorkspace.Member sami = await Workspace.AddPersonToAsync("Sami Nasser", (ArtId, TeamRole.Member));
        DecisionRequestForm form = new() { TaskId = TaskId, Question = "Which style?", DeciderId = sami.Id };
        await Mona.DecisionRequests.AskAsync(form, Ct);
        form.DecisionRequestId = (await AskedAsync()).Id;
        form.Context = $"Two quotes for [@x](hasana:person/{Huda.Id})";
        await omar.DecisionRequests.ChangeAsync(form, Ct);
        form.DeciderId = omar.Id;
        await Mona.DecisionRequests.ChangeAsync(form, Ct);
        DecisionRequestView asked = await AskedAsync();
        await omar.DecisionRequests.DecideAsync(new DecideForm { TaskId = TaskId, DecisionRequestId = asked.Id, Version = asked.Version, Outcome = DecisionOutcome.Answered, Answer = "Go flat" }, Ct);

        await PassAsync(MINUTE);

        Assert.StartsWith("Two quotes for", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notices_about_two_tasks_go_as_two_messages()
    {
        await MentionHudaAsync("one");
        await MentionHudaAsync("two", await Mona.QuickAddAsync(ProjectId, "Ink the hero"));

        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(Phone).Count);
    }

    [Fact]
    public async Task A_joined_message_that_met_trouble_is_tried_again_as_one()
    {
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await MentionHudaAsync("one");
        await MentionHudaAsync("two");
        await PassAsync(MINUTE);
        Assert.Equal(1, Service.Asked);
        Service.Refusal = null;

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.StartsWith("and 1 more", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Servers_that_send_at_once_send_one_message()
    {
        await MentionHudaAsync("one");
        await MentionHudaAsync("two");
        await MentionHudaAsync("three");
        Workspace.Server.Clock.Advance(MINUTE);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Server.SendDueNoticesAsync()));

        Assert.StartsWith("and 2 more", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opening_a_message_marks_what_it_stands_for_as_seen_and_leaves_others_items_alone()
    {
        await MentionHudaAsync("one");
        await MentionHudaAsync("two");
        await Huda.AssignAsync(TaskId, Mona.Id);
        IInboxService monaInbox = Workspace.Server.Api<IInboxService>(Mona.Browser);
        long monas = Assert.Single(await monaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id;
        long[] mine = (await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Select(item => item.Id).ToArray();

        await HudaInbox.MarkItemsSeenAsync([.. mine, monas], Ct);

        Assert.All(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct), item => Assert.False(item.IsNew));
        Assert.True(Assert.Single(await monaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).IsNew);
    }

    /// <summary>Has Mona hand their task off to Engineering, whose lead gives it to Huda.</summary>
    private async Task HandToHudaAsync()
    {
        long engineering = await Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member rami = await Workspace.AddPersonToAsync("Rami Saleh", (engineering, TeamRole.Lead));
        await using (HasanaDbContext db = Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = engineering, PersonId = Huda.Id, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        await Mona.AssignAsync(TaskId, Mona.Id);
        await Mona.HandOffAsync(TaskId, engineering);
        await rami.AcceptAsync(TaskId, Huda.Id);
    }

    private async Task<DecisionRequestView> AskedAsync() => Assert.Single((await Mona.Tasks.GetTaskAsync(TaskId, Ct)).DecisionRequests!);
}
