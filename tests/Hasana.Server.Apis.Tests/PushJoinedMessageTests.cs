using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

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

    private async Task<DecisionRequestView> AskedAsync() => Assert.Single((await Mona.Tasks.GetTaskAsync(TaskId, Ct)).DecisionRequests!);
}
