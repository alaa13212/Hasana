using Hasana.Application.AccessRequests;
using Hasana.Application.Agents;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.WizardRounds;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Inbox tools of the agent of Sami, who leads Art, driven through the MCP endpoint.</summary>
public sealed class AgentInboxToolTests(PostgresContainer postgres) : AgentToolTestsBase(postgres)
{
    private const int PAGE = 50;

    private protected override TestWorkspace.Member Person => Cast.Sami;

    private IInboxService Inbox => Cast.Workspace.Server.Api<IInboxService>(Cast.Sami.Browser);

    [Fact]
    public async Task A_queue_lists_groups_as_one_row_with_their_items_and_leaves_everything_New()
    {
        long first = await AssignNewAsync("Sketch");
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await AssignNewAsync("Ink");
        await using McpClient dina = await OpenAsync(Cast.Dina);
        await dina.CallOkAsync("update_task", new { update = new { taskId = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Paint"), assigneeId = Cast.Sami.Id } });

        AgentInboxList read = await ListAsync(AgentInboxPart.AssignedToMe);

        Assert.Equal([(InboxQueue.AssignedToMe, 2), (InboxQueue.TeamIntake, 0), (InboxQueue.ReviewsForMe, 0), (InboxQueue.WaitingOnOthers, 0), (InboxQueue.Activity, 1)], read.Queues.Select(queue => (queue.Queue, queue.NewCount)));
        Assert.Equal((2, null), (read.Rows.Total, read.Rows.NextCursor));
        (AgentInboxRow lone, AgentInboxRow group) = (read.Rows.Items[0], read.Rows.Items[1]);
        Assert.Equal((false, 1, "Dina Saleh[bot] assigned you Paint"), (lone.IsGroup, lone.Count, Assert.Single(lone.Items).Text));
        Assert.Equal((true, 2, "Mona Al-Saud assigned you 2 tasks", true, false), (group.IsGroup, group.Count, group.Text, group.IsNew, group.IsWaitingForAnswer));
        Assert.Equal([second, first], group.Items.Select(item => item.TaskId!.Value));
        Assert.Equal(group.Items[0].Id, group.ItemId);
        Assert.All(await Inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct), item => Assert.True(item.IsNew));
    }

    [Fact]
    public async Task Rows_come_50_at_a_time()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        DateTimeOffset now = Cast.Workspace.Server.Clock.GetUtcNow();
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.InboxItems.AddRange(Enumerable.Range(0, PAGE + 1).Select(minute => new InboxItem
            {
                RecipientId = Cast.Sami.Id,
                Queue = InboxQueue.WaitingOnOthers,
                Kind = NoticeKind.ReviewChangesRequested,
                ActorId = Cast.Mona.Id,
                ActorKind = ActorKind.Person,
                TaskId = task,
                CreatedAt = now.AddMinutes(-minute),
            }));
            await db.SaveChangesAsync(Ct);
        }

        AgentInboxList first = await ListAsync(AgentInboxPart.WaitingOnOthers);
        AgentInboxList last = await ListAsync(AgentInboxPart.WaitingOnOthers, first.Rows.NextCursor);

        Assert.Equal((PAGE, PAGE + 1, 1, null), (first.Rows.Items.Count, first.Rows.Total, last.Rows.Items.Count, last.Rows.NextCursor));
        Assert.Equal(PAGE + 1, first.Rows.Items.Concat(last.Rows.Items).Select(row => row.ItemId).Distinct().Count());
        await Agent.AssertRefusedAsync(Refusal.InvalidAgentPage, ("list_inbox", McpClientCalls.Args(new { part = "Activity", cursor = "next" })));
    }

    [Fact]
    public async Task A_whole_group_or_one_item_is_snoozed_archived_and_put_back()
    {
        await AssignNewAsync("Sketch");
        await AssignNewAsync("Ink");
        await AssignNewAsync("Paint");
        AgentInboxRow group = Assert.Single((await ListAsync(AgentInboxPart.AssignedToMe)).Rows.Items);
        long alone = group.Items[1].Id;

        await Agent.CallOkAsync("snooze_inbox", new { rows = new[] { Row(alone) }, period = "OneWeek" });

        AgentInboxRow snoozed = Assert.Single((await ListAsync(AgentInboxPart.Snoozed)).Rows.Items);
        Assert.Equal((alone, false, Cast.Workspace.Server.Clock.GetUtcNow().AddDays(7)), (snoozed.ItemId, snoozed.IsGroup, snoozed.Items[0].SnoozedUntil));

        await Agent.CallOkAsync("archive_inbox", new { rows = new[] { Row(group.ItemId, isGroup: true), Row(alone) } });

        Assert.Empty((await ListAsync(AgentInboxPart.AssignedToMe)).Rows.Items);
        Assert.Equal([1, 2], (await ListAsync(AgentInboxPart.Archived)).Rows.Items.Select(row => row.Count).Order());
        Assert.All(await Inbox.GetArchivedAsync(Ct), item => Assert.True(item.IsNew));

        await Agent.CallOkAsync("restore_inbox", new { rows = new[] { Row(group.ItemId, isGroup: true) } });

        Assert.Equal(2, Assert.Single((await ListAsync(AgentInboxPart.AssignedToMe)).Rows.Items).Count);
        Assert.Equal(alone, Assert.Single((await ListAsync(AgentInboxPart.Archived)).Rows.Items).ItemId);
    }

    [Theory]
    [InlineData("ThreeHours", 3)]
    [InlineData("OneDay", 24)]
    public async Task Snoozing_takes_the_lengths_of_the_app(string period, int hours)
    {
        await AssignNewAsync("Sketch");
        long item = Assert.Single((await ListAsync(AgentInboxPart.AssignedToMe)).Rows.Items).ItemId;

        await Agent.CallOkAsync("snooze_inbox", new { rows = new[] { Row(item) }, period });

        Assert.Equal(Cast.Workspace.Server.Clock.GetUtcNow().AddHours(hours), Assert.Single(await Inbox.GetSnoozedAsync(Ct)).SnoozedUntil);
    }

    [Fact]
    public async Task One_row_in_the_way_leaves_every_row_as_it_was()
    {
        await AssignNewAsync("Sketch");
        long assigned = Assert.Single((await ListAsync(AgentInboxPart.AssignedToMe)).Rows.Items).ItemId;
        long decision = await AskSamiAsync();
        object[] tooMany = Enumerable.Repeat(Row(assigned), 101).ToArray();

        await Agent.AssertRefusedAsync(Refusal.InboxItemWaitsForAnswer, ("archive_inbox", McpClientCalls.Args(new { rows = new[] { Row(assigned), Row(decision) } })));
        foreach (string tool in new[] { "archive_inbox", "restore_inbox" })
            await Agent.AssertRefusedAsync(Refusal.UnknownInboxItem, (tool, McpClientCalls.Args(new { rows = new[] { Row(assigned), Row(TestWorkspace.UNKNOWN_ID) } })));

        await Agent.AssertRefusedAsync(Refusal.UnknownInboxItem, ("snooze_inbox", McpClientCalls.Args(new { rows = new[] { Row(assigned), Row(TestWorkspace.UNKNOWN_ID) }, period = "OneDay" })));
        Assert.StartsWith($"Refused: {Refusal.AgentListTooLong}.", McpClientCalls.TextOf(await Agent.CallToolAsync("archive_inbox", McpClientCalls.Args(new { rows = tooMany }), cancellationToken: Ct)));

        Assert.Equal((assigned, decision), (Assert.Single(await Inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id, Assert.Single(await Inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Id));
        Assert.Empty(await Inbox.GetArchivedAsync(Ct));
    }

    [Fact]
    public async Task A_decision_the_person_owes_is_snoozed_but_archived_only_once_it_is_made()
    {
        long item = await AskSamiAsync();
        await AssertHeldAsync(item, AgentInboxPart.ReviewsForMe);
        DecisionRequestView decision = Assert.Single((await Cast.Sami.Tasks.GetTaskAsync((await Inbox.GetSnoozedAsync(Ct))[0].TaskId!.Value, Ct)).DecisionRequests!);

        await Cast.Sami.DecisionRequests.DecideAsync(new DecideForm { TaskId = (await Inbox.GetSnoozedAsync(Ct))[0].TaskId!.Value, DecisionRequestId = decision.Id, Outcome = DecisionOutcome.Answered, Answer = "Blue.", Version = decision.Version }, Ct);

        await AssertArchivedAsync(item);
    }

    [Fact]
    public async Task A_verdict_the_person_owes_and_its_reminder_are_archived_only_once_it_is_given()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sami);
        InboxItemView asked = Assert.Single(await Inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            (await db.InboxItems.FindAsync([asked.Id], Ct))!.Kind = NoticeKind.ReviewLate;
            await db.SaveChangesAsync(Ct);
        }

        await AssertHeldAsync(asked.Id, AgentInboxPart.ReviewsForMe);
        await Cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await Cast.Sami.FirstDeliverableIdAsync(task), Round = 1, Revision = 0, Verdict = Verdict.Approve }, Ct);

        await AssertArchivedAsync(asked.Id);
    }

    [Fact]
    public async Task A_Wizard_round_the_person_is_asked_is_archived_only_once_they_finish_it()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await using McpClient mona = await OpenAsync(Cast.Mona);
        long round = (await mona.ReadAsync<CreatedItem>("add_wizard_round", new { round = new { taskId = task, name = "checkout", content = WizardFiles.ROUND, personIds = new[] { Cast.Sami.Id } } })).Id;
        long item = Assert.Single(await Inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Id;

        await AssertHeldAsync(item, AgentInboxPart.ReviewsForMe);
        IWizardRoundService rounds = Cast.Workspace.Server.Api<IWizardRoundService>(Cast.Sami.Browser);
        await rounds.AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Blue" }), Ct);
        await rounds.FinishAsync(round, Ct);

        await AssertArchivedAsync(item);
    }

    [Fact]
    public async Task An_Access_request_is_archived_only_once_it_is_answered()
    {
        InboxItemView item = await AskSamiForAccessAsync();

        await AssertHeldAsync(item.Id, AgentInboxPart.TeamIntake);
        await Cast.Workspace.Server.Api<IAccessRequestService>(Cast.Sami.Browser).GrantAsync(item.AccessRequest!.Id, Ct);

        await AssertArchivedAsync(item.Id);
    }

    [Fact]
    public async Task An_Access_request_the_person_may_answer_no_longer_is_archived_while_it_is_open()
    {
        InboxItemView item = await AskSamiForAccessAsync();
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Sami.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAccessRequest, () => Cast.Workspace.Server.Api<IAccessRequestService>(Cast.Sami.Browser).GrantAsync(item.AccessRequest!.Id, Ct));

        AgentInboxItem listed = Assert.Single(Assert.Single((await ListAsync(AgentInboxPart.TeamIntake)).Rows.Items).Items);
        await Agent.CallOkAsync("archive_inbox", new { rows = new[] { Row(item.Id) } });

        Assert.Equal((item.Id, false, false), (listed.Id, listed.IsWaitingForAnswer, listed.IsSettled));
        Assert.Equal(item.Id, Assert.Single(await Inbox.GetArchivedAsync(Ct)).Id);
    }

    [Fact]
    public async Task What_waits_for_a_team_is_archived_by_the_agent_and_what_waits_for_the_person_still_by_them()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which blue?", TeamId = Cast.ArtId }, Ct);
        await Cast.Mona.AssignTeamAsync(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink"), Cast.ArtId);
        IReadOnlyList<AgentInboxRow> team = (await ListAsync(AgentInboxPart.TeamIntake)).Rows.Items;
        long owed = await AskSamiAsync();

        Assert.Equal([false, false], team.Select(row => row.IsWaitingForAnswer));
        await Agent.CallOkAsync("archive_inbox", new { rows = team.Select(row => Row(row.ItemId, row.IsGroup)) });
        await Inbox.ArchiveAsync(owed);

        Assert.Equal(3, (await Inbox.GetArchivedAsync(Ct)).Count);
    }

    [Fact]
    public async Task A_connection_that_may_only_read_lists_the_Inbox_and_puts_nothing_away()
    {
        await AssignNewAsync("Sketch");
        await using McpClient reader = await OpenAsync(Cast.Sami, AgentAccess.ReadOnly);

        long item = Assert.Single((await reader.ReadAsync<AgentInboxList>("list_inbox", new { part = "AssignedToMe" })).Rows.Items).ItemId;
        foreach (string tool in new[] { "archive_inbox", "restore_inbox", "snooze_inbox" })
            await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, (tool, McpClientCalls.Args(new { rows = new[] { Row(item) }, period = "OneDay" })));
    }

    private static object Row(long itemId, bool isGroup = false) => new { itemId, isGroup };

    private Task<AgentInboxList> ListAsync(AgentInboxPart part, string? cursor = null) => Agent.ReadAsync<AgentInboxList>("list_inbox", new { part = part.ToString(), cursor });

    /// <summary>Adds a task named <paramref name="name" /> that Mona assigns to Sami.</summary>
    private async Task<long> AssignNewAsync(string name)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Cast.Mona.AssignAsync(task, Cast.Sami.Id);
        return task;
    }

    /// <summary>Asks Sami for a decision, and answers the id of the Inbox item that tells them.</summary>
    private async Task<long> AskSamiAsync()
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Palette");
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which blue?", DeciderId = Cast.Sami.Id }, Ct);
        return Assert.Single(await Inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Id;
    }

    /// <summary>Has Omar ask for a project that Sami answers for, and answers the Inbox item that tells Sami.</summary>
    private async Task<InboxItemView> AskSamiForAccessAsync()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Zeppelin", (Cast.ArtId, ItemVisibility.Private));
        IPortfolioService portfolios = Cast.Workspace.Server.Api<IPortfolioService>(Cast.Sami.Browser);
        long launches = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = Cast.ArtId }, Ct);
        await Cast.Workspace.Server.Api<IPortfolioService>(Cast.Mona.Browser).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = launches, AddedProjectIds = [secret] }, Ct);
        await Cast.Workspace.Server.Api<IAccessRequestService>(Cast.Omar.Browser).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Project, ItemId = secret }, Ct);
        return Assert.Single(await Inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    /// <summary>Fails unless the item, listed in <paramref name="part" />, waits for an answer, cannot be archived and can be snoozed.</summary>
    private async Task AssertHeldAsync(long itemId, AgentInboxPart part)
    {
        AgentInboxRow held = (await ListAsync(part)).Rows.Items.Single(row => row.ItemId == itemId);
        Assert.Equal((true, false), (held.IsWaitingForAnswer, held.Items[0].IsSettled));
        await Agent.AssertRefusedAsync(Refusal.InboxItemWaitsForAnswer, ("archive_inbox", McpClientCalls.Args(new { rows = new[] { Row(itemId) } })));
        await Agent.CallOkAsync("snooze_inbox", new { rows = new[] { Row(itemId) }, period = "OneDay" });
        Assert.True(Assert.Single((await ListAsync(AgentInboxPart.Snoozed)).Rows.Items).IsWaitingForAnswer);
    }

    /// <summary>Archives the item and fails unless that works and it is settled.</summary>
    private async Task AssertArchivedAsync(long itemId)
    {
        await Agent.CallOkAsync("archive_inbox", new { rows = new[] { Row(itemId) } });
        AgentInboxRow archived = (await ListAsync(AgentInboxPart.Archived)).Rows.Items.Single(row => row.ItemId == itemId);
        Assert.Equal((false, true), (archived.IsWaitingForAnswer, archived.Items[0].IsSettled));
    }
}
