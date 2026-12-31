using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads and writes the Expected deliverables of a task with, and hands them over, driven through the MCP endpoint.</summary>
public sealed class AgentExpectedToolTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    private const string CHANGE = "change_expected_deliverables";
    private const string HAND_OVER = "hand_over_expected_deliverable";
    private const string REQUEST = "request_approval";
    private const string TAKE_BACK = "take_back_expected_deliverable";
    private const string HUDA_BY_AGENT = "Huda Karim[bot]";

    /// <summary>What only the query for the missing items of completed tasks holds.</summary>
    private const string MISSING_READ = "e.state NOT IN (2, 1) AND e.task_id = ANY";

    private static readonly string FILE = Convert.ToBase64String(Encoding.UTF8.GetBytes("a hero"));

    [Fact]
    public async Task An_agent_writes_the_list_and_reads_it_with_what_is_missing()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await using McpClient agent = await OpenAsync(Cast.Mona);
        AgentExpectedOptions options = await agent.ReadAsync<AgentExpectedOptions>("get_expected_options", new { taskId = Cast.TaskId });
        AgentExpectedKind link = Assert.Single(options.Kinds, kind => kind.Carries == DeliverableCarries.Link);
        Assert.Contains(options.Approvers, person => person.Id == Cast.Lina.Id);
        Assert.Contains(options.ApproverTeams, team => team.Id == Cast.ArtId);

        AddedExpectedDeliverables added = await agent.ReadAsync<AddedExpectedDeliverables>(CHANGE, Change(items:
        [
            new { name = "Hero", kindId = link.Id, note = "1920 wide", approver = new { personId = Cast.Lina.Id } },
            new { kindId = link.Id },
            new { name = "Proofread" },
        ]));
        await agent.CallOkAsync(CHANGE, Change([new { id = added.Ids[0], note = "3840 wide" }, new { id = added.Ids[1], name = "Logo", kindId = 0 }], added.Ids[2]));

        AgentExpectedDeliverables list = await ReadAsync(agent);
        Assert.Equal(["Hero", "Logo"], list.Missing);
        Assert.Equal((0, 2, true), (list.Delivered, list.Needed, list.CanAdd));
        AgentExpectedDeliverable hero = list.Items[0];
        Assert.Equal((added.Ids[0], "Hero", ExpectedState.Missing, DeliverableCarries.Link, "3840 wide"), (hero.Id, hero.Name, hero.State, hero.Carries, hero.Note));
        Assert.Equal(new AgentExpectedApprover(ExpectedApproverKind.Person, Cast.Lina.Id, "Lina Haddad"), hero.Approver);
        Assert.Equal(hero.Approver, hero.ApproverNow);
        Assert.Equal((true, false, true, false), (hero.CanChange, hero.CanHandOver, hero.CanRequestApproval, hero.CanTakeBack));
        Assert.Equal((null, null, true), (list.Items[1].Kind, list.Items[1].Approver, list.Items[1].CanHandOver));
        Assert.Contains(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedDeliverableAdded && entry.Actor.Name == "Mona Al-Saud[bot]");
        Assert.Single(await ToldAsync(Cast.Huda, NoticeKind.ExpectedDeliverablesChanged));

        await agent.CallOkAsync(CHANGE, Change([new { id = added.Ids[0], approver = new { } }]));
        Assert.Null((await ReadAsync(agent)).Items[0].Approver);
    }

    [Fact]
    public async Task A_change_is_refused_whole_where_the_person_may_not_write_the_list()
    {
        long hero = await ExpectLinkAsync("Hero");
        await using McpClient assignee = await OpenAsync(Cast.Huda);
        await using McpClient asking = await OpenAsync(Cast.Mona);

        await assignee.AssertRefusedAsync(Refusal.ExpectedDeliverableChangeNotAllowed, (CHANGE, McpClientCalls.Args(Change([new { name = "Logo" }]))));
        await assignee.AssertRefusedAsync(Refusal.ExpectedDeliverableChangeNotAllowed, (CHANGE, McpClientCalls.Args(Change([], hero))));
        Assert.Empty((await assignee.ReadAsync<AgentExpectedOptions>("get_expected_options", new { taskId = Cast.TaskId })).Kinds);
        await asking.AssertRefusedAsync(Refusal.MissingExpectedDeliverableName, (CHANGE, McpClientCalls.Args(Change([new { name = "Logo" }, new { note = "Small" }]))));
        await asking.AssertRefusedAsync(Refusal.UnknownExpectedDeliverable, (CHANGE, McpClientCalls.Args(Change([new { name = "Logo" }, new { id = hero + 1000, name = "Gone" }]))));
        await asking.AssertRefusedAsync(Refusal.ReviewReviewerNotAllowed, (CHANGE, McpClientCalls.Args(Change([new { id = hero, approver = new { personId = Cast.Lina.Id, teamId = Cast.ArtId } }]))));

        AgentExpectedDeliverables list = await ReadAsync(assignee);
        Assert.Equal(["Hero"], list.Missing);
        Assert.False(list.CanAdd);
    }

    [Fact]
    public async Task An_agent_hands_items_over_with_a_link_a_file_an_attachment_and_a_tick()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long linkKind = await LinkKindAsync();
        long link = await ExpectAsync(new ExpectedDeliverableForm { Name = "Hero", KindId = linkKind });
        long picked = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo", KindId = linkKind });
        long file = await ExpectAsync(new ExpectedDeliverableForm { Name = "Poster", KindId = await FileKindAsync() });
        long plain = await ExpectAsync(new ExpectedDeliverableForm { Name = "Proofread" });
        await using McpClient agent = await OpenAsync(Cast.Huda);
        await agent.CallOkAsync("add_attachments", new { attachments = new { taskId = Cast.TaskId, links = new[] { new { url = "https://example.com/logo", name = "Logo sheet" } } } });
        long attachment = Assert.Single((await agent.ReadAsync<AgentTask>("get_task", new { taskId = Cast.TaskId })).Attachments).Id;

        await agent.AssertRefusedAsync(Refusal.AgentHandOverUnclear, (HAND_OVER, McpClientCalls.Args(Work(link, ("link", new { url = HERO }), ("attachmentId", attachment)))));
        await agent.CallOkAsync(HAND_OVER, Work(link, ("link", new { url = HERO })));
        await agent.CallOkAsync(HAND_OVER, Work(picked, ("attachmentId", attachment)));
        await agent.CallOkAsync(HAND_OVER, Work(file, ("file", new { name = "poster.txt", contentBase64 = FILE })));
        Assert.Equal(["Proofread"], (await ReadAsync(agent)).Missing);
        await agent.CallOkAsync(HAND_OVER, Work(plain));

        AgentExpectedDeliverables list = await ReadAsync(agent);
        Assert.Equal((4, 4, 0), (list.Delivered, list.Needed, list.Missing.Count));
        Assert.Equal([HERO, "https://example.com/logo", null, null], list.Items.Select(item => item.Attachments.SingleOrDefault()?.Url));
        Assert.Equal("poster.txt", Assert.Single(list.Items[2].Attachments).Name);
        Assert.Equal(4, (await HistoryAsync()).Count(entry => entry.Kind == ActivityKind.ExpectedDeliverableHandedOver && entry.Actor.Name == HUDA_BY_AGENT));
        Assert.Equal(HUDA_BY_AGENT, Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver)).Actor.Name);
    }

    [Fact]
    public async Task An_agent_of_anyone_who_may_change_the_task_hands_over_takes_back_and_marks_not_needed()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long plain = await ExpectAsync(new ExpectedDeliverableForm { Name = "Proofread" });
        await using McpClient agent = await OpenAsync(Cast.Lina);
        TestWorkspace.Member reader = await Cast.Workspace.AddPersonToAsync("Dana Omar", (await Cast.Workspace.CreateTeamAsync("Sound"), TeamRole.Member));
        await using McpClient other = await OpenAsync(reader);
        object named = new { taskId = Cast.TaskId, expectedId = plain };

        await other.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, (HAND_OVER, McpClientCalls.Args(Work(plain))));
        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableNotHandedOver, (TAKE_BACK, McpClientCalls.Args(named)));
        await agent.CallOkAsync(HAND_OVER, Work(plain));
        Assert.True((await ReadAsync(agent)).Items[0].CanTakeBack);
        await agent.CallOkAsync(TAKE_BACK, named);
        Assert.Equal(["Proofread"], (await ReadAsync(agent)).Missing);
        await agent.AssertRefusedAsync(Refusal.MissingNotNeededReason, ("mark_expected_not_needed", McpClientCalls.Args(new { taskId = Cast.TaskId, expectedId = plain, reason = " " })));
        await agent.CallOkAsync("mark_expected_not_needed", new { taskId = Cast.TaskId, expectedId = plain, reason = "Nobody reads it" });

        AgentExpectedDeliverables list = await ReadAsync(agent);
        Assert.Equal((0, 0, "Nobody reads it", true), (list.Needed, list.Missing.Count, list.Items[0].NotNeededReason, list.Items[0].CanPutBack));
        Assert.Equal("Lina Haddad[bot]", Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedDeliverableNotNeeded).Actor.Name);

        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableNotNeeded, (TAKE_BACK, McpClientCalls.Args(named)));
        await agent.CallOkAsync("put_back_expected_deliverable", named);
        Assert.Equal(["Proofread"], (await ReadAsync(agent)).Missing);
    }

    [Fact]
    public async Task An_agent_asks_approval_of_the_items_it_chooses_and_takes_the_request_back()
    {
        long hero = await ExpectLinkAsync("Hero");
        await ExpectLinkAsync("Logo");
        long poster = await ExpectAsync(new ExpectedDeliverableForm { Name = "Poster", KindId = await FileKindAsync(), Approver = ExpectedApprover.Team(Cast.EngineeringId) });
        await using McpClient agent = await OpenAsync(Cast.Huda);
        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableNeedsReview, (HAND_OVER, McpClientCalls.Args(Work(hero, ("link", new { url = HERO })))));

        await agent.CallOkAsync(REQUEST, Request(new { expectedId = hero, link = HERO }, new { expectedId = poster, files = new[] { new { name = "poster.txt", contentBase64 = FILE } } }));

        Assert.Equal([ExpectedState.InReview, ExpectedState.Missing, ExpectedState.InReview], await StatesAsync());
        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal((HERO, Cast.Lina.Id, "Look at the hand", HUDA_BY_AGENT), (asked[0].Link, Assert.Single(asked[0].Reviewers).Person.Id, asked[0].Rounds[0].Note, asked[0].Rounds[0].AskedBy.Name));
        Assert.Equal((Cast.EngineeringId, "poster.txt"), (asked[1].Team!.Id, Assert.Single(asked[1].Rounds[0].Attachments!).Name));
        Assert.Equal(HUDA_BY_AGENT, Assert.Single(await ToldAsync(Cast.Lina, NoticeKind.ReviewRequested)).Actor.Name);
        IReadOnlyList<AgentActionView> acts = (await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Huda.Browser).GetByAgentsAsync(new AgentActivityQuery(), Ct)).Items;
        Assert.Equal([HUDA_BY_AGENT, HUDA_BY_AGENT], acts.Where(act => act.Kind == AgentActionKind.ReviewRequest).Select(act => act.Actor.Name));
        Assert.Equal(["Hero", "Poster"], acts.Where(act => act.Kind == AgentActionKind.ReviewRequest).Select(act => act.Deliverable!.Value.GoesBy.Name).Order());
        Assert.Equal(["Hero", "Logo", "Poster"], (await ReadAsync(agent)).Missing);

        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, (TAKE_BACK, McpClientCalls.Args(new { taskId = Cast.TaskId, expectedId = hero })));
        await agent.CallOkAsync("cancel_approval_request", new { taskId = Cast.TaskId });
        Assert.All(await StatesAsync(), state => Assert.Equal(ExpectedState.Missing, state));
    }

    [Fact]
    public async Task What_an_agent_asked_about_a_deliverable_that_goes_meanwhile_is_left_out_of_its_activity()
    {
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectLinkAsync("Logo");
        await using McpClient agent = await OpenAsync(Cast.Huda);
        await agent.CallOkAsync(REQUEST, Request(new { expectedId = hero, link = HERO }, new { expectedId = logo, link = HERO }));
        long gone = (await DetailAsync()).Review!.Deliverables[0].Id;
        BeforeQuery headingsRead = new(UnnamedDeliverableTests.HEADINGS_READ);
        Cast.Workspace.Server.Intercept(headingsRead);
        headingsRead.Run(() => Cast.Workspace.RemoveDeliverableDirectlyAsync(gone));

        IReadOnlyList<AgentActionView> acts = (await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Huda.Browser).GetByAgentsAsync(new AgentActivityQuery(), Ct)).Items;

        Assert.Equal("Logo", Assert.Single(acts, act => act.Kind == AgentActionKind.ReviewRequest).Deliverable!.Value.GoesBy.Name);
    }

    [Fact]
    public async Task An_approver_who_cannot_be_worked_out_is_to_be_named_and_the_refusal_says_for_which_items()
    {
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo", KindId = await LinkKindAsync(), Approver = ExpectedApprover.Person(Cast.Mona.Id) });
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Lina.Id);
        await using McpClient assignee = await OpenAsync(Cast.Lina);
        await using McpClient approver = await OpenAsync(Cast.Mona);

        AgentExpectedDeliverable read = (await ReadAsync(assignee)).Items[0];
        Assert.Equal((Cast.Lina.Id, null), (read.Approver!.Id, read.ApproverNow));
        string refused = await RefusalAsync(assignee, Request(new { expectedId = hero, link = HERO }, new { expectedId = logo, link = HERO }));
        Assert.StartsWith("Refused: MissingReviewer.", refused, StringComparison.Ordinal);
        Assert.EndsWith($"name them with reviewerIds or teamId, from get_expected_options:\n{hero} \"Hero\"", refused, StringComparison.Ordinal);
        Assert.EndsWith($"\n{hero} \"Hero\"\n{logo} \"Logo\"", await RefusalAsync(approver, Request(new { expectedId = hero, link = HERO }, new { expectedId = logo, link = HERO })), StringComparison.Ordinal);
        Assert.Null((await DetailAsync()).Review);

        await assignee.CallOkAsync(REQUEST, Request(new { expectedId = hero, link = HERO, reviewerIds = new[] { Cast.Huda.Id } }, new { expectedId = logo, link = HERO }));

        Assert.Equal([Cast.Huda.Id, Cast.Mona.Id], (await DetailAsync()).Review!.Deliverables.Select(deliverable => Assert.Single(deliverable.Reviewers).Person.Id));
    }

    [Fact]
    public async Task One_sent_back_is_asked_about_again_of_the_same_reviewers_together_with_another()
    {
        long hero = await SentBackAsync();
        long poster = await ExpectAsync(new ExpectedDeliverableForm { Name = "Poster", KindId = await FileKindAsync(), Approver = ExpectedApprover.Person(Cast.Mona.Id) });
        await using McpClient agent = await OpenAsync(Cast.Huda);
        Assert.Equal((ExpectedState.SentBack, true), (await ReadAsync(agent)).Items.Select(item => (item.State, item.CanRequestApproval)).First());
        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableNotHandedOver, (TAKE_BACK, McpClientCalls.Args(new { taskId = Cast.TaskId, expectedId = hero })));
        object[] files = [new { name = "notes.txt", contentBase64 = FILE }];

        await agent.CallOkAsync(REQUEST, Request(new { expectedId = hero, files }, new { expectedId = poster, files }));

        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;
        DeliverableView again = asked.Single(deliverable => deliverable.Name == "Hero");
        Assert.Equal((2, HERO, Cast.Lina.Id, "Look at the hand"), (again.Rounds.Count, again.Link, Assert.Single(again.Reviewers).Person.Id, again.Rounds[^1].Note));
        Assert.All(asked, deliverable => Assert.Equal("notes.txt", Assert.Single(deliverable.Rounds[^1].Attachments!).Name));
        Assert.Equal([ExpectedState.InReview, ExpectedState.InReview], await StatesAsync());
    }

    [Fact]
    public async Task Asking_approval_is_refused_whole_where_the_person_may_not_change_the_task_or_an_item_is_not_left()
    {
        long hero = await ExpectLinkAsync("Hero");
        long logo = await ExpectLinkAsync("Logo");
        await AskAsync(Asked(hero));
        TestWorkspace.Member reader = await Cast.Workspace.AddPersonToAsync("Dana Omar", (await Cast.Workspace.CreateTeamAsync("Sound"), TeamRole.Member));
        await using McpClient other = await OpenAsync(reader);
        await using McpClient agent = await OpenAsync(Cast.Huda);

        await other.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, (REQUEST, McpClientCalls.Args(Request(new { expectedId = logo, link = HERO }))));
        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, (REQUEST, McpClientCalls.Args(Request(new { expectedId = logo, link = HERO }, new { expectedId = hero, link = HERO }))));
        await agent.AssertRefusedAsync(Refusal.UnknownExpectedDeliverable, (REQUEST, McpClientCalls.Args(Request(new { expectedId = logo + 1000, link = HERO }))));

        Assert.Equal([ExpectedState.InReview, ExpectedState.Missing], await StatesAsync());
    }

    [Fact]
    public async Task Completing_tasks_names_what_each_is_missing_and_reopening_names_nothing()
    {
        await ExpectLinkAsync("Hero");
        await ExpectAsync(new ExpectedDeliverableForm { KindId = await LinkKindAsync() });
        long other = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        await using McpClient agent = await OpenAsync(Cast.Huda);

        AgentCompletionResult one = await CompleteAsync(agent, new { isCompleted = true, taskId = Cast.TaskId });
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
        AgentCompletionResult reopened = await CompleteAsync(agent, new { isCompleted = false, taskId = Cast.TaskId });
        AgentCompletionResult several = await CompleteAsync(agent, new { isCompleted = true, taskIds = new[] { Cast.TaskId, other } });

        Assert.Empty(reopened.CompletedWithMissing);
        Assert.All([one, several], result =>
        {
            AgentTaskMissing missing = Assert.Single(result.CompletedWithMissing);
            Assert.Equal(Cast.TaskId, missing.TaskId);
            Assert.Equal(["Hero", "Link"], missing.Missing);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_agent_that_completes_a_Milestone_has_the_asking_side_told_what_is_missing(bool isForSeveral)
    {
        await ExpectLinkAsync("Hero");
        await Cast.Lina.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = Cast.TaskId, IsMilestone = true }, Ct);
        await using McpClient agent = await OpenAsync(Cast.Huda);

        await CompleteAsync(agent, isForSeveral ? new { isCompleted = true, taskIds = new[] { Cast.TaskId } } : new { isCompleted = true, taskId = Cast.TaskId });

        InboxItemView told = Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));
        Assert.EndsWith("with \u2068Hero\u2069 missing", told.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_completion_whose_missing_items_cannot_be_read_completes_nothing(bool isForSeveral)
    {
        await ExpectLinkAsync("Hero");
        await using McpClient agent = await OpenAsync(Cast.Huda);
        object completion = isForSeveral ? new { isCompleted = true, taskIds = new[] { Cast.TaskId } } : new { isCompleted = true, taskId = Cast.TaskId };
        using (FailingWrites.Of(Cast.Workspace.Server, MISSING_READ))
            Assert.True((await agent.CallToolAsync("set_completed", McpClientCalls.Args(completion), cancellationToken: Ct)).IsError);

        Assert.NotEqual(WorkStatus.Done, (await DetailAsync()).Status);
        Assert.Equal(["Hero"], Assert.Single((await CompleteAsync(agent, completion)).CompletedWithMissing).Missing);
    }

    [Fact]
    public async Task Who_is_asked_is_decided_once_nobody_else_changes_the_task()
    {
        long hero = await ExpectLinkAsync("Hero");
        await using McpClient agent = await OpenAsync(Cast.Huda);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction other = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {Cast.TaskId} FOR NO KEY UPDATE", Ct);
        await db.ExpectedDeliverables.Where(item => item.Id == hero).ExecuteUpdateAsync(update => update.SetProperty(item => item.ApproverId, Cast.Mona.Id), Ct);

        Task asking = agent.CallOkAsync(REQUEST, Request(new { expectedId = hero, link = HERO }));
        await Cast.Workspace.Server.WaitForBlockedByAsync(db);
        await other.CommitAsync(Ct);
        await asking;

        Assert.Equal(Cast.Mona.Id, Assert.Single(Assert.Single((await DetailAsync()).Review!.Deliverables).Reviewers).Person.Id);
    }

    [Fact]
    public async Task One_sent_back_whose_only_approver_was_deactivated_is_asked_of_somebody_named()
    {
        long hero = await SentBackAsync();
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Lina.Id, Ct);

        await AssertAskedOnceNamedAsync(Cast.Huda, hero);
    }

    [Fact]
    public async Task One_sent_back_that_its_approver_asks_about_again_is_asked_of_somebody_named() => await AssertAskedOnceNamedAsync(Cast.Lina, await SentBackAsync());

    [Fact]
    public async Task One_sent_back_that_a_reviewer_beside_the_approver_asks_about_again_drops_nobody_unsaid()
    {
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Lina.Id, Cast.Mona.Id));
        await AnswerAsync(Cast.Mona, (hero, Verdict.RequestChanges));
        await using McpClient agent = await OpenAsync(Cast.Mona);

        Assert.StartsWith("Refused: MissingReviewer.", await RefusalAsync(agent, Request(new { expectedId = hero })), StringComparison.Ordinal);

        Assert.Single(Assert.Single((await DetailAsync()).Review!.Deliverables).Rounds);
    }

    [Fact]
    public async Task One_sent_back_by_somebody_named_in_place_of_the_approver_is_asked_of_them_again()
    {
        long hero = await ExpectLinkAsync("Hero");
        await RequestAsync(Cast.Huda, Asked(hero, Cast.Mona.Id));
        await AnswerAsync(Cast.Mona, (hero, Verdict.RequestChanges));
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Lina.Id, Ct);
        await using McpClient agent = await OpenAsync(Cast.Huda);

        await agent.CallOkAsync(REQUEST, Request(new { expectedId = hero }));

        DeliverableView again = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((2, Cast.Mona.Id), (again.Rounds.Count, Assert.Single(again.Reviewers).Person.Id));
    }

    [Fact]
    public async Task An_approval_of_the_last_item_tells_that_the_agent_who_asked_for_it_handed_it_over()
    {
        long hero = await ExpectLinkAsync("Hero");
        await using McpClient agent = await OpenAsync(Cast.Huda);
        await agent.CallOkAsync(REQUEST, Request(new { expectedId = hero, link = HERO }));

        await AnswerAsync(hero, Verdict.Approve);

        Assert.Equal(HUDA_BY_AGENT, Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver)).Actor.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Taking_items_off_an_approved_task_completes_it_once_whatever_their_order(bool isMissingFirst)
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(logo), Reason = "Gone" }, Ct);
        await AskAsync(new DeliverableForm { Name = "Draft" });
        await ApproveDraftAsync();
        await using McpClient agent = await OpenAsync(Cast.Mona);

        await agent.CallOkAsync(CHANGE, Change([], isMissingFirst ? [copy, logo] : [logo, copy]));

        TaskDetail detail = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, 0), (detail.Status, detail.Expected.Items.Count));
        IReadOnlyList<ActivityView> history = await HistoryAsync();
        Assert.Equal(2, history.Count(entry => entry.Kind == ActivityKind.ExpectedDeliverableRemoved));
        Assert.Single(history, entry => entry.Kind == ActivityKind.StatusChanged && entry.To == nameof(WorkStatus.Approved));
    }

    [Fact]
    public async Task An_item_added_as_the_last_missing_one_goes_keeps_an_approved_task_open()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        await AskAsync(new DeliverableForm { Name = "Draft" });
        await ApproveDraftAsync();
        await using McpClient agent = await OpenAsync(Cast.Mona);

        await agent.CallOkAsync(CHANGE, Change([new { name = "Logo" }], copy));

        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        Assert.Equal(["Logo"], (await ReadAsync(agent)).Missing);
    }

    [Fact]
    public async Task The_limit_counts_what_a_change_leaves_on_the_list()
    {
        await using McpClient agent = await OpenAsync(Cast.Mona);
        AddedExpectedDeliverables added = await agent.ReadAsync<AddedExpectedDeliverables>(CHANGE, Change(Enumerable.Range(1, ExpectedDeliverable.MAX_PER_TASK).Select(number => (object)new { name = $"Item {number}" }).ToArray()));

        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableLimitReached, (CHANGE, McpClientCalls.Args(Change([new { name = "Hero" }, new { name = "Logo" }], added.Ids[0]))));
        AddedExpectedDeliverables swapped = await agent.ReadAsync<AddedExpectedDeliverables>(CHANGE, Change([new { name = "Hero" }], added.Ids[0]));

        AgentExpectedDeliverables list = await ReadAsync(agent);
        Assert.Equal(ExpectedDeliverable.MAX_PER_TASK, list.Items.Count);
        Assert.Equal((Assert.Single(swapped.Ids), "Hero", "Item 2"), (list.Items[^1].Id, list.Items[^1].Name, list.Items[0].Name));
    }

    private static Task<AgentCompletionResult> CompleteAsync(McpClient agent, object completion) => agent.ReadAsync<AgentCompletionResult>("set_completed", completion);

    private static async Task<string> RefusalAsync(McpClient agent, object request)
    {
        CallToolResult refused = await agent.CallToolAsync(REQUEST, McpClientCalls.Args(request), cancellationToken: Ct);
        return McpClientCalls.TextOf(refused);
    }

    /// <summary>Has the agent of <paramref name="member" /> ask about the sent back item with <paramref name="id" /> again, refused until it names Mona.</summary>
    private async Task AssertAskedOnceNamedAsync(TestWorkspace.Member member, long id)
    {
        await using McpClient agent = await OpenAsync(member);
        Assert.True((await ReadAsync(agent)).Items[0].CanRequestApproval);

        string refused = await RefusalAsync(agent, Request(new { expectedId = id }));
        Assert.StartsWith("Refused: MissingReviewer.", refused, StringComparison.Ordinal);
        Assert.EndsWith($"name them with reviewerIds or teamId, from get_expected_options:\n{id} \"Hero\"", refused, StringComparison.Ordinal);

        await agent.CallOkAsync(REQUEST, Request(new { expectedId = id, reviewerIds = new[] { Cast.Mona.Id } }));
        DeliverableView again = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((2, HERO, Cast.Mona.Id), (again.Rounds.Count, again.Link, Assert.Single(again.Reviewers).Person.Id));
    }

    private async Task ApproveDraftAsync()
    {
        DeliverableView draft = Assert.Single((await DetailAsync()).Review!.Deliverables);
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = draft.Id, Round = 1, Revision = draft.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person) => await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser)).AccessToken);

    private async Task<AgentExpectedDeliverables> ReadAsync(McpClient agent) => (await agent.ReadAsync<AgentTask>("get_task", new { taskId = Cast.TaskId })).ExpectedDeliverables!;

    private async Task<long> FileKindAsync()
    {
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
        return (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Print file").Id;
    }

    private object Change(object[] items, params long[] removeIds) => new { change = new { taskId = Cast.TaskId, items, removeIds } };

    /// <summary>Hands the item with <paramref name="id" /> over as each of <paramref name="parts" />, by the name of its argument.</summary>
    private object Work(long id, params (string Name, object Value)[] parts)
    {
        Dictionary<string, object> work = parts.ToDictionary(part => part.Name, part => part.Value);
        (work["taskId"], work["expectedId"]) = (Cast.TaskId, id);
        return new { work };
    }

    private object Request(params object[] items) => new { request = new { taskId = Cast.TaskId, items, note = "Look at the hand" } };
}
