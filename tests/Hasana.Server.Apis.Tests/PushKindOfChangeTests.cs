using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which kind push sends of one change that assigned a task to Huda and mentioned them in its description.</summary>
[Collection<OrganisationTests>]
public sealed class PushKindOfChangeTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    [Theory]
    [InlineData("en", "mentioned you in the description of Sketch the hero")]
    [InlineData("ar", "تمت الإشارة إليك في وصف المهمة Sketch the hero")]
    public async Task A_Mention_is_sent_in_its_own_words_when_the_kind_that_asks_most_is_off(string language, string sentence)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        await AssignAndMentionHudaAsync();
        await ChooseAsync(NoticeTopic.AssignedToMe, false);
        InboxItemView item = await SingleItemAsync();

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Contains(sentence, Plain(Of(message, "title")), StringComparison.Ordinal);
        Assert.Equal((string.Empty, $"/inbox?view=all&item={item.Id}", $"inbox-{item.Id}"), (Of(message, "body"), Of(message, "url"), Of(message, "tag")));
        Assert.Equal(NoticeKind.Assigned, item.Kind);
        await HudaInbox.MarkItemsSeenAsync([item.Id], Ct);
        Assert.False((await SingleItemAsync()).IsNew);
        Assert.Equal(0, await CountKeptAsync());
    }

    [Fact]
    public async Task The_kind_that_asks_most_is_sent_alone_and_counted_once_when_every_kind_is_on()
    {
        await AssignAndMentionHudaAsync();
        InboxItemView item = await SingleItemAsync();

        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal((item.Text, string.Empty), (Of(message, "title"), Of(message, "body")));
    }

    [Fact]
    public async Task Nothing_is_sent_when_every_kind_of_the_change_is_off_and_the_Inbox_has_its_item()
    {
        await ChooseAsync(NoticeTopic.AssignedToMe, false);
        await ChooseAsync(NoticeTopic.Mentions, false);
        await AssignAndMentionHudaAsync();

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
        Assert.Equal(NoticeKind.Assigned, (await SingleItemAsync()).Kind);
        Assert.Equal(0, await CountKeptAsync());
    }

    [Fact]
    public async Task The_Mention_is_sent_when_the_task_went_to_someone_else_within_the_minute()
    {
        await AssignAndMentionHudaAsync();
        await Mona.AssignAsync(TaskId, Mona.Id);

        await PassAsync(MINUTE);

        Assert.Contains("mentioned you", Of(Assert.Single(Service.MessagesOf(Phone)), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_kind_is_sent_of_a_task_the_person_may_no_longer_read()
    {
        await AssignAndMentionHudaAsync();
        await Mona.AssignAsync(TaskId, Mona.Id);
        await Huda.Followers.UnfollowTaskAsync(TaskId, Ct);
        await Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = ProjectId, Visibility = ItemVisibility.Private }, Ct);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.TeamMemberships.Where(membership => membership.PersonId == Huda.Id).ExecuteDeleteAsync(Ct);

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    [InlineData("snoozed")]
    public async Task No_kind_is_sent_once_the_Inbox_item_was_dealt_with(string dealt)
    {
        await ChooseAsync(NoticeTopic.AssignedToMe, false);
        await AssignAndMentionHudaAsync();
        long item = (await SingleItemAsync()).Id;
        await DealWithAsync(item, dealt);

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
        Assert.Empty(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(dealt == "snoozed" ? 1 : 0, (await HudaInbox.GetSnoozedAsync(Ct)).Count);
        Assert.Equal(dealt == "archived" ? 1 : 0, (await HudaInbox.GetArchivedAsync(Ct)).Count);
    }

    [Theory]
    [InlineData(true, "assigned", "and 1 more about this task")]
    [InlineData(false, "mentioned you in a comment", "and 1 more about this task\nlook here")]
    public async Task A_joined_message_counts_the_kinds_of_one_change_once_and_quotes_only_what_leads_it(bool isAssignmentOn, string sentence, string body)
    {
        await ChooseAsync(NoticeTopic.AssignedToMe, isAssignmentOn);
        await AssignAndMentionHudaAsync();
        await PassAsync(SECOND);
        await MentionHudaAsync("look here");

        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Contains(sentence, Of(message, "title"), StringComparison.Ordinal);
        Assert.Equal(isAssignmentOn ? body : $"{body} @Huda Karim", Plain(Of(message, "body")));
        long[] shown = [(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id, (await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Single().Id];
        Assert.Equal(shown.Order(), Of(message, "url").Split(["item=", "&with="], StringSplitOptions.None).Skip(1).Select(long.Parse).Order());
    }

    [Fact]
    public async Task The_other_kinds_stay_until_every_device_got_the_message()
    {
        using FakePushDevice laptop = new();
        await PushOf(Huda with { Browser = Workspace.Server.CreateSessionBrowser(Huda.Id) }).TurnOnAsync(laptop.Form, Ct);
        await ChooseAsync(NoticeTopic.AssignedToMe, false);
        await AssignAndMentionHudaAsync();
        (Service.Refusal, Service.RefusedDevice) = (HttpStatusCode.ServiceUnavailable, laptop);
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal(1, await CountKeptAsync());
        Service.Refusal = null;

        await PassAsync(MINUTE);

        Assert.All([Phone, laptop], device => Assert.Contains("mentioned you", Of(Assert.Single(Service.MessagesOf(device)), "title"), StringComparison.Ordinal));
        Assert.Equal(0, await CountKeptAsync());
    }

    [Fact]
    public async Task The_other_kinds_go_when_devices_finish_at_the_same_time()
    {
        using FakePushDevice laptop = new();
        await PushOf(Huda with { Browser = Workspace.Server.CreateSessionBrowser(Huda.Id) }).TurnOnAsync(laptop.Form, Ct);
        await AssignAndMentionHudaAsync();

        Workspace.Server.Clock.Advance(MINUTE);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Server.SendDueNoticesAsync()));
        await PassAsync(MINUTE);

        Assert.All([Phone, laptop], device => Assert.Single(Service.MessagesOf(device)));
        Assert.Equal(0, await CountKeptAsync());
    }

    [Fact]
    public async Task Push_off_for_everyone_drops_the_other_kinds_with_what_waits()
    {
        await AssignAndMentionHudaAsync();
        Assert.Equal(1, await CountKeptAsync());

        await ChangeSettingsAsync(form => form.IsPushOn = false);

        Assert.Equal(0, await CountKeptAsync());
        Assert.Equal(NoticeKind.Assigned, (await SingleItemAsync()).Kind);
    }

    /// <summary>Has Mona's agent assign the task to Huda and mention them in its description in one change.</summary>
    private Task AssignAndMentionHudaAsync() => AtAddressAsync(string.Empty, async () =>
    {
        await using McpClient agent = await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(Mona.Browser)).AccessToken);
        await agent.CallOkAsync("update_task", new { update = new { taskId = TaskId, description = $"[@x](hasana:person/{Huda.Id})", assigneeId = Huda.Id } });
    });

    /// <summary>The one item in Huda's Inbox.</summary>
    private async Task<InboxItemView> SingleItemAsync()
    {
        List<InboxItemView> items = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            items.AddRange(await HudaInbox.GetItemsAsync(queue, Ct));

        Assert.Equal(items.Count(item => item.IsNew), (await HudaInbox.GetQueuesAsync(Ct)).Sum(queue => queue.NewCount));
        return Assert.Single(items);
    }

    /// <summary>How many notices wait behind an Inbox item.</summary>
    private async Task<int> CountKeptAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.InboxItems.CountAsync(item => item.InFrontId != null, Ct);
    }
}
