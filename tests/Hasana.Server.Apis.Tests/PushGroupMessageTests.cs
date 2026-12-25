using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Selections;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Notices of one Inbox group that push sends as one message.</summary>
public sealed class PushGroupMessageTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private static readonly TimeSpan FIVE_MINUTES = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData("en", "Mona Al-Saud assigned you 3 tasks")]
    [InlineData("ar", "أُسندت إليك 3 مهام بواسطة Mona Al-Saud")]
    public async Task A_group_goes_as_the_sentence_and_count_of_its_row_once_a_minute_passes_without_another(string language, string sentence)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        for (int count = 0; count < 3; count++)
        {
            await AssignNewAsync();
            await PassAsync(MINUTE - SECOND);
        }

        Assert.Empty(Service.MessagesOf(Phone));
        await PassAsync(SECOND);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal((sentence, string.Empty, $"/inbox?view=all&group={items[0].Id}"), (Plain(Of(message, "title")), Of(message, "body"), Of(message, "url")));
        Assert.Equal(items[0].Group!.Text, Of(message, "title"));
    }

    [Fact]
    public async Task A_group_that_keeps_growing_goes_5_minutes_after_its_first_and_the_next_message_counts_only_what_came_since()
    {
        for (int count = 0; count < 6; count++)
        {
            Assert.Empty(Service.MessagesOf(Phone));
            await AssignNewAsync();
            await PassAsync(FIVE_MINUTES / 6);
        }

        Assert.Equal(["Mona Al-Saud assigned you 6 tasks"], Titles());

        await AssignNewAsync();
        await AssignNewAsync();
        await PassAsync(MINUTE);

        Assert.Equal(["Mona Al-Saud assigned you 6 tasks", "Mona Al-Saud assigned you 2 tasks"], Titles());
        Assert.Equal(8, (await AssignedAsync())[0].Group!.Count);
    }

    [Fact]
    public async Task A_change_to_many_tasks_is_one_message_that_counts_all_and_names_none_private_or_not()
    {
        const int COUNT = 60;
        long secret = await Mona.CreateProjectAsync("Quiet work", (ArtId, ItemVisibility.Private));
        List<long> tasks = [];
        for (int task = 0; task < COUNT; task++)
            tasks.Add(await Mona.QuickAddAsync(task % 2 == 0 ? secret : ProjectId, "Plan the surprise"));
        await Workspace.Server.Api<ISelectionService>(Mona.Browser).AssignAsync(new SelectionAssignmentForm { TaskIds = tasks, PersonId = Huda.Id }, Ct);

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal(("Mona Al-Saud assigned you 60 tasks", string.Empty), (Plain(Of(message, "title")), Of(message, "body")));
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    [InlineData("snoozed")]
    public async Task What_was_dealt_with_is_not_counted_and_one_left_goes_as_an_ordinary_message(string dealt)
    {
        for (int count = 0; count < 4; count++)
            await AssignNewAsync();
        long[] items = (await AssignedAsync()).Select(item => item.Id).ToArray();
        await DealWithAsync(items[0], dealt);
        await PassAsync(MINUTE);
        Assert.Equal(["Mona Al-Saud assigned you 3 tasks"], Titles());
        await HudaInbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        HashSet<long> old = (await AssignedAsync()).Select(item => item.Id).ToHashSet();

        await AssignNewAsync();
        await AssignNewAsync();
        InboxItemView[] added = (await AssignedAsync()).Where(item => !old.Contains(item.Id)).ToArray();
        await DealWithAsync(added[0].Id, dealt);
        await PassAsync(MINUTE);

        JsonObject message = Service.MessagesOf(Phone)[^1];
        Assert.Equal((added[1].Text, $"/inbox?view=all&item={added[1].Id}"), (Of(message, "title"), Of(message, "url")));

        await AssignNewAsync();
        await AssignNewAsync();
        await HudaInbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(Phone).Count);
    }

    [Fact]
    public async Task A_notice_that_does_not_group_goes_by_itself_beside_the_group_with_its_task()
    {
        long task = await AssignNewAsync();
        await AssignNewAsync();
        await MentionHudaAsync("look here", task);

        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(Phone).Count);
        Assert.Contains("Mona Al-Saud assigned you 2 tasks", Titles());
        JsonObject mention = Service.MessagesOf(Phone).Single(message => Of(message, "body").Length > 0);
        Assert.StartsWith("look here", Of(mention, "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mentions_behind_assignments_the_person_turned_off_keep_a_message_each()
    {
        await ChooseAsync(NoticeTopic.AssignedToMe, false);
        long[] tasks = [TaskId, await Mona.QuickAddAsync(ProjectId, "Ink the hero")];
        await AtAddressAsync(string.Empty, async () =>
        {
            await using McpClient agent = await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(Mona.Browser)).AccessToken);
            foreach (long taskId in tasks)
                await agent.CallOkAsync("update_task", new { update = new { taskId, description = $"[@x](hasana:person/{Huda.Id})", assigneeId = Huda.Id } });
        });

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(Phone).Count);
        Assert.All(Titles(), title => Assert.Contains("mentioned you", title, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Not this season", "Not this season")]
    [InlineData("Too late", "")]
    public async Task One_reason_for_declining_every_task_is_added_once_and_different_reasons_are_not(string secondReason, string body)
    {
        TestWorkspace.Member lead = await Workspace.AddPersonToAsync("Lina Farouk", (ArtId, TeamRole.Lead));
        List<long> asked = [];
        for (int task = 0; task < 3; task++)
        {
            asked.Add(await Huda.QuickAddAsync(ProjectId, $"Poster {task}"));
            await Huda.AssignTeamAsync(asked[^1], ArtId);
        }

        ISelectionService selections = Workspace.Server.Api<ISelectionService>(lead.Browser);
        await selections.DeclineAsync(new SelectionDeclineForm { TaskIds = asked[..2], Reason = "Not this season" }, Ct);
        await selections.DeclineAsync(new SelectionDeclineForm { TaskIds = asked[2..], Reason = secondReason }, Ct);

        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal(("Lina Farouk declined 3 tasks", body), (Plain(Of(message, "title")), Of(message, "body")));
    }

    [Fact]
    public async Task A_group_that_met_trouble_is_tried_again_as_one()
    {
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await AssignNewAsync();
        await AssignNewAsync();
        await PassAsync(MINUTE);
        Assert.Equal(1, Service.Asked);
        Service.Refusal = null;

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.Equal(["Mona Al-Saud assigned you 2 tasks"], Titles());
    }

    [Fact]
    public async Task Servers_that_send_at_once_send_the_group_once()
    {
        for (int count = 0; count < 5; count++)
            await AssignNewAsync();
        Workspace.Server.Clock.Advance(MINUTE);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Workspace.Server.SendDueNoticesAsync()));

        Assert.Equal(["Mona Al-Saud assigned you 5 tasks"], Titles());
    }

    private List<string> Titles() => Service.MessagesOf(Phone).Select(message => Plain(Of(message, "title"))).ToList();

    private async Task<long> AssignNewAsync()
    {
        long task = await Mona.QuickAddAsync(ProjectId, "Ink the hero");
        await Mona.AssignAsync(task, Huda.Id);
        return task;
    }

    private Task<IReadOnlyList<InboxItemView>> AssignedAsync() => HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct);
}
