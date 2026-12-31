using Hasana.Application.Agents;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a task is completed whose review holds an approved deliverable beside a cancelled one.</summary>
public sealed class CancelledBesideApprovedTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    private const string DRAFT = "Draft";
    private const string VIDEO = "Video";
    private const string SOUND = "Sound";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_task_is_completed_by_hand_once_nobody_is_asked_any_more_and_not_by_itself(bool isCompletedByApproval)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = isCompletedByApproval }, Ct);
        await AskDraftApprovedBesideAsync(new DeliverableForm { Name = VIDEO });
        await AssertHeldAsync(WorkStatus.InReview, Refusal.ReviewOrDecisionOpen);

        await CancelAsync();
        TaskDetail cancelled = await DetailAsync();
        Assert.Equal((WorkStatus.InProgress, null), (cancelled.Status, cancelled.CompletionRefusal));

        await CompleteAsync(Way.OneByHand);
        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task It_moves_between_the_open_statuses_by_hand_once_nobody_is_asked_any_more()
    {
        await AskDraftApprovedBesideAsync(new DeliverableForm { Name = VIDEO });
        await CancelAsync();

        foreach (WorkStatus status in new[] { WorkStatus.ToDo, WorkStatus.InProgress })
        {
            await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = status }, Ct);
            Assert.Equal(status, (await DetailAsync()).Status);
        }
    }

    [Theory]
    [InlineData(null, WorkStatus.InReview, Refusal.ReviewOrDecisionOpen)]
    [InlineData(Verdict.RequestChanges, WorkStatus.ChangesRequested, Refusal.ReviewOrDecisionOpen)]
    [InlineData(Verdict.Reject, WorkStatus.ReviewRejected, Refusal.RejectedWorkNotCompleted)]
    public async Task A_deliverable_that_waits_or_was_sent_back_beside_them_still_holds_the_task_open(Verdict? verdict, WorkStatus status, Refusal refusal)
    {
        await AskDraftApprovedBesideAsync(new DeliverableForm { Name = VIDEO }, new DeliverableForm { Name = SOUND });
        if (verdict is { } given)
            await GiveAsync(VIDEO, given);

        await CancelAsync();
        if (verdict is null)
            await Cast.Huda.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = (await NamedAsync(VIDEO)).Id }, Ct);

        await AssertHeldAsync(status, refusal);
    }

    [Theory]
    [InlineData(Way.OneByHand)]
    [InlineData(Way.SeveralByHand)]
    [InlineData(Way.OneByAgent)]
    [InlineData(Way.SeveralByAgent)]
    public async Task However_it_is_completed_the_item_whose_request_was_cancelled_is_told_as_missing(Way way)
    {
        long hero = await ExpectLinkAsync("Hero");
        await AskDraftApprovedBesideAsync(Asked(hero));
        await CancelAsync();
        Assert.Equal("Hero", Assert.Single(await Expected(Cast.Huda).GetMissingAsync(Cast.TaskId, Ct)).Name);

        await CompleteAsync(way);

        Assert.Equal(WorkStatus.Done, (await DetailAsync()).Status);
        Assert.EndsWith("with \u2068Hero\u2069 missing", Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted)).Text, StringComparison.Ordinal);
    }

    /// <summary>Has Huda ask Lina to approve a draft and <paramref name="others" />, and Lina approve the draft.</summary>
    private async Task AskDraftApprovedBesideAsync(params DeliverableForm[] others)
    {
        if ((await DetailAsync()).Assignee?.Id != Cast.Huda.Id)
            await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);

        await AskAsync([new DeliverableForm { Name = DRAFT }, .. others]);
        await GiveAsync(DRAFT, Verdict.Approve);
    }

    private Task CancelAsync() => Cast.Huda.Reviews.CancelRequestAsync(Cast.TaskId, Ct);

    private async Task GiveAsync(string name, Verdict verdict)
    {
        DeliverableView asked = await NamedAsync(name);
        await Cast.Lina.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = Cast.TaskId, DeliverableId = asked.Id, Round = 1, Revision = asked.Rounds[^1].Revision, Verdict = verdict, Comment = "Noted" }, Ct);
    }

    private async Task<DeliverableView> NamedAsync(string name) => (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == name);

    private async Task AssertHeldAsync(WorkStatus status, Refusal refusal)
    {
        TaskDetail held = await DetailAsync();
        Assert.Equal((status, refusal), (held.Status, held.CompletionRefusal));
        await TestWorkspace.AssertRefusedAsync(refusal, () => CompleteAsync(Way.OneByHand));
        SelectionRefusedException refused = await Assert.ThrowsAsync<SelectionRefusedException>(() => CompleteAsync(Way.SeveralByHand));
        Assert.Equal(refusal, Assert.Single(refused.Tasks).Reason);
        await using McpClient agent = await OpenAgentAsync();
        Assert.True((await agent.CallToolAsync("set_completed", McpClientCalls.Args(new { isCompleted = true, taskId = Cast.TaskId }), cancellationToken: Ct)).IsError);
        Assert.Equal(status, (await DetailAsync()).Status);
    }

    /// <summary>Has Huda complete the task, with another one where the way is for several.</summary>
    private async Task CompleteAsync(Way way)
    {
        if (way == Way.OneByHand)
        {
            await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);
            return;
        }

        if (way == Way.OneByAgent)
        {
            await CompleteByAgentWithHeroMissingAsync(new { isCompleted = true, taskId = Cast.TaskId });
            return;
        }

        long[] several = [Cast.TaskId, await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink the hero")];
        if (way == Way.SeveralByAgent)
            await CompleteByAgentWithHeroMissingAsync(new { isCompleted = true, taskIds = several });
        else
            await Cast.Workspace.Server.Api<ISelectionService>(Cast.Huda.Browser).SetStatusAsync(new SelectionStatusForm { TaskIds = [.. several], Status = WorkStatus.Done }, Ct);
    }

    private async Task CompleteByAgentWithHeroMissingAsync(object completion)
    {
        await using McpClient agent = await OpenAgentAsync();
        AgentCompletionResult completed = await agent.ReadAsync<AgentCompletionResult>("set_completed", completion);
        Assert.Equal(["Hero"], Assert.Single(completed.CompletedWithMissing).Missing);
    }

    private async Task<McpClient> OpenAgentAsync() =>
        await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Huda.Browser)).AccessToken);

    /// <summary>How a task is completed.</summary>
    public enum Way
    {
        OneByHand,
        SeveralByHand,
        OneByAgent,
        SeveralByAgent,
    }
}
