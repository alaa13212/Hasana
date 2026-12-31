using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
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
        await agent.CallOkAsync(HAND_OVER, Work(plain));
        Assert.True((await ReadAsync(agent)).Items[0].CanTakeBack);
        await agent.CallOkAsync(TAKE_BACK, named);
        Assert.Equal(["Proofread"], (await ReadAsync(agent)).Missing);
        await agent.AssertRefusedAsync(Refusal.MissingNotNeededReason, ("mark_expected_not_needed", McpClientCalls.Args(new { taskId = Cast.TaskId, expectedId = plain, reason = " " })));
        await agent.CallOkAsync("mark_expected_not_needed", new { taskId = Cast.TaskId, expectedId = plain, reason = "Nobody reads it" });

        AgentExpectedDeliverables list = await ReadAsync(agent);
        Assert.Equal((0, 0, "Nobody reads it", true), (list.Needed, list.Missing.Count, list.Items[0].NotNeededReason, list.Items[0].CanPutBack));
        Assert.Equal("Lina Haddad[bot]", Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedDeliverableNotNeeded).Actor.Name);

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
        Assert.Equal(["Hero", "Logo", "Poster"], (await ReadAsync(agent)).Missing);

        await agent.AssertRefusedAsync(Refusal.ExpectedDeliverableInReview, (TAKE_BACK, McpClientCalls.Args(new { taskId = Cast.TaskId, expectedId = hero })));
        await agent.CallOkAsync("cancel_approval_request", new { taskId = Cast.TaskId });
        Assert.All(await StatesAsync(), state => Assert.Equal(ExpectedState.Missing, state));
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

    private static Task<AgentCompletionResult> CompleteAsync(McpClient agent, object completion) => agent.ReadAsync<AgentCompletionResult>("set_completed", completion);

    private static async Task<string> RefusalAsync(McpClient agent, object request)
    {
        CallToolResult refused = await agent.CallToolAsync(REQUEST, McpClientCalls.Args(request), cancellationToken: Ct);
        return McpClientCalls.TextOf(refused);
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
