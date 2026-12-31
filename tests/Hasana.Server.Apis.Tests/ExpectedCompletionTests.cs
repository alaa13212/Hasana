using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a task completes and returns while its list has missing items.</summary>
public sealed class ExpectedCompletionTests(PostgresContainer postgres) : ExpectedReviewTestsBase(postgres)
{
    [Theory]
    [InlineData(Way.HandedOver)]
    [InlineData(Way.NotNeeded)]
    [InlineData(Way.Removed)]
    [InlineData(Way.Approved)]
    public async Task An_approved_task_is_In_progress_until_nothing_on_its_list_is_missing_and_completes_then(Way way)
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        long logo = await ExpectLastAsync(way);
        await AskAsync(new DeliverableForm { Name = "Draft" });

        await ApproveAsync(Cast.Lina, "Draft");
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(copy)), Ct);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));

        await SettleLastAsync(logo, way);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));
        Assert.Equal(way is Way.HandedOver or Way.Approved ? 1 : 0, (await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver)).Count);
    }

    [Theory]
    [InlineData(Way.HandedOver)]
    [InlineData(Way.NotNeeded)]
    public async Task The_Requester_is_told_once_of_what_completes_their_approved_task(Way way)
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await RequestAsync(Cast.Omar, new DeliverableForm { Name = "Draft", ReviewerIds = [Cast.Rami.Id] });
        await ApproveAsync(Cast.Rami, "Draft");

        if (way == Way.HandedOver)
            await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(logo)), Ct);
        else
            await Expected(Cast.Omar).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(logo), Reason = "Gone" }, Ct);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        int completed = (await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted)).Count;
        int notNeeded = (await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverableNotNeeded)).Count;
        Assert.Equal(1, completed + notNeeded);
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Theory]
    [InlineData(Way.HandedOver)]
    [InlineData(Way.NotNeeded)]
    [InlineData(Way.Removed)]
    [InlineData(Way.Approved)]
    public async Task A_task_handed_off_returns_once_it_is_approved_and_nothing_on_its_list_is_missing(Way way)
    {
        await HandOffToHudaAsync();
        long logo = await ExpectLastAsync(way);
        await RequestAsync(Cast.Huda, new DeliverableForm { Name = "Draft", ReviewerIds = [Cast.Omar.Id] });

        await ApproveAsync(Cast.Omar, "Draft");
        Assert.Equal((WorkStatus.InProgress, Cast.Huda.Id), await PlaceAsync());

        await SettleLastAsync(logo, way);

        Assert.Equal((WorkStatus.InProgress, Cast.Omar.Id), await PlaceAsync());
        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ReturnedOnApproval);
        Assert.Empty(await ToldAsync(Cast.Omar, NoticeKind.ExpectedDeliverablesChanged));
        Assert.Empty(await ToldAsync(Cast.Omar, NoticeKind.ExpectedDeliverablesHandedOver));

        long notes = await ExpectAsync(new ExpectedDeliverableForm { Name = "Notes" });
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(notes)), Ct);
        Assert.Equal((WorkStatus.InProgress, Cast.Omar.Id), await PlaceAsync());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task An_approval_that_waited_returns_a_task_handed_off_meanwhile_to_who_did_that(bool isCompletedByApproval, bool isLastReviewed)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = isCompletedByApproval }, Ct);
        await HandOffToHudaAsync();
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo", Approver = isLastReviewed ? ExpectedApprover.Person(Cast.Omar.Id) : null });
        await RequestAsync(Cast.Huda, new DeliverableForm { Name = "Draft", ReviewerIds = [Cast.Omar.Id] });
        await ApproveAsync(Cast.Omar, "Draft");
        await Cast.Huda.HandOffAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Rami.Id);

        if (isLastReviewed)
        {
            await RequestAsync(Cast.Rami, new DeliverableForm { ExpectedId = logo, ReviewerIds = [Cast.Omar.Id] });
            await AnswerAsync(Cast.Omar, (logo, Verdict.Approve));
        }
        else
            await Expected(Cast.Rami).HandOverAsync(new HandOverForm(KeyOf(logo)), Ct);

        Assert.Equal((WorkStatus.InProgress, Cast.Huda.Id), await PlaceAsync());
        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.ReturnedOnApproval);
        Assert.Empty(await ToldAsync(Cast.Huda, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Theory]
    [InlineData(true, WorkStatus.Approved)]
    [InlineData(false, WorkStatus.InProgress)]
    public async Task An_approval_that_waited_while_the_task_went_back_to_an_Intake_does_there_what_any_approval_does(bool isCompletedByApproval, WorkStatus status)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = isCompletedByApproval }, Ct);
        await HandOffToHudaAsync();
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await RequestAsync(Cast.Huda, new DeliverableForm { Name = "Draft", ReviewerIds = [Cast.Omar.Id] });
        await ApproveAsync(Cast.Omar, "Draft");
        await Cast.Huda.ReturnAsync(Cast.TaskId, "Too busy");

        await Expected(Cast.Mona).RemoveAsync(KeyOf(logo), Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((status, null, Cast.ArtId), (detail.Status, detail.Assignee, detail.AssigneeTeam!.Id));
        Assert.DoesNotContain(await HistoryAsync(), entry => entry.Kind is ActivityKind.ReturnedOnApproval or ActivityKind.ReturnedOnApprovalToIntake);
    }

    [Fact]
    public async Task Who_handed_the_task_off_and_left_the_team_since_hears_that_the_last_item_was_handed_over()
    {
        await HandOffToHudaAsync();
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await RequestAsync(Cast.Huda, new DeliverableForm { Name = "Draft", ReviewerIds = [Cast.Omar.Id] });
        await ApproveAsync(Cast.Omar, "Draft");
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.EngineeringId, Cast.Omar.Id, Ct);

        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(logo)), Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((null, Cast.EngineeringId), (detail.Assignee, detail.AssigneeTeam!.Id));
        Assert.Single(await ToldAsync(Cast.Omar, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Single(await ToldAsync(Cast.Rami, NoticeKind.LandedInIntake), item => item.IsNew);
        Assert.Empty(await ToldAsync(Cast.Rami, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Fact]
    public async Task An_item_asked_again_that_kept_approvals_approve_at_once_completes_the_task()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, ShouldCountStaleApprovals = true }, Ct);
        long hero = await ExpectLinkAsync("Hero");
        await AskAsync(new DeliverableForm { ExpectedId = hero, Link = HERO, ReviewerIds = [Cast.Lina.Id, Cast.Mona.Id] });
        await AnswerAsync(Cast.Mona, (hero, Verdict.Approve));
        await AnswerAsync(hero, Verdict.RequestChanges);

        await RequestAsync(Cast.Huda, Asked(hero, Cast.Mona.Id));

        Assert.Equal((WorkStatus.Approved, ExpectedState.Delivered), ((await DetailAsync()).Status, (await ItemAsync(hero)).State));
    }

    [Fact]
    public async Task An_approval_that_waited_for_nothing_returns_no_task_handed_off_later()
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await AskAsync(new DeliverableForm { Name = "Draft" });
        await ApproveAsync(Cast.Lina, "Draft");
        await Cast.Huda.HandOffAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);

        await Expected(Cast.Huda).SaveAsync(new ExpectedDeliverableForm { TaskId = Cast.TaskId, Name = "Notes" }, Ct);
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf((await DetailAsync()).Expected.Items[0].Id)), Ct);

        Assert.Equal((WorkStatus.InProgress, Cast.Omar.Id), await PlaceAsync());
    }

    [Fact]
    public async Task A_task_no_approval_completes_stays_open_when_its_last_item_is_handed_over()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(copy)), Ct);
        Assert.Equal(WorkStatus.ToDo, (await DetailAsync()).Status);
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));

        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await AskAsync(new DeliverableForm { Name = "Draft" });
        await ApproveAsync(Cast.Lina, "Draft");
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(logo)), Ct);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Undone)]
    public async Task The_asking_side_hears_of_a_completion_which_items_were_missing(HeldEnd? end)
    {
        await HandOffToHudaAsync();
        await ExpectAsync(new ExpectedDeliverableForm { KindId = (await Expected(Cast.Mona).GetOptionsAsync(Cast.TaskId, Ct)).Kinds.First(kind => kind.Carries == DeliverableCarries.Link).Id, Approver = ExpectedApprover.Person(Cast.Omar.Id) });
        await ExpectAsync(new ExpectedDeliverableForm { Name = "Tell the shop team" });
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        long icons = await ExpectAsync(new ExpectedDeliverableForm { Name = "Icons" });
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(copy)), Ct);
        await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(icons), Reason = "Gone" }, Ct);

        Assert.Equal([new ExpectedDeliverableName(null, DeliverableCarries.Link), new ExpectedDeliverableName("Tell the shop team", null)], await Expected(Cast.Huda).GetMissingAsync(Cast.TaskId, Ct));
        StatusChangeResult completed = await Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done, IsNoticeHeld = end is not null }, Ct);
        if (end is { } ending)
        {
            Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted));
            await Cast.Workspace.EndOfferAsync(Cast.Huda, (completed.UndoToken!.Value, ending));
        }

        string[] expected = end is HeldEnd.Undone ? [] : ["Huda Karim completed Sketch the hero with Link and Tell the shop team missing"];
        Assert.Equal(expected, await WordsAsync(Cast.Mona));
        Assert.Equal(expected, await WordsAsync(Cast.Omar));
        Assert.Empty(await WordsAsync(Cast.Huda));
    }

    [Fact]
    public async Task Only_the_Requester_hears_of_a_completion_with_nothing_missing()
    {
        await HandOffToHudaAsync();
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(copy)), Ct);

        await CompleteAsync(Cast.Huda, Cast.TaskId);

        Assert.Equal(["Huda Karim completed Sketch the hero, which you asked for"], await WordsAsync(Cast.Mona));
        Assert.Empty(await WordsAsync(Cast.Omar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_a_Requester_who_assigned_the_task_hears_of_a_completion_only_when_items_are_missing(bool isMissing)
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        Assert.Null((await DetailAsync()).Requester);
        long copy = await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        if (!isMissing)
            await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(copy)), Ct);

        await CompleteAsync(Cast.Huda, Cast.TaskId);

        Assert.Equal(isMissing ? ["Huda Karim completed Sketch the hero with Copy missing"] : [], await WordsAsync(Cast.Mona));
    }

    [Fact]
    public async Task Tasks_completed_together_tell_which_items_each_missed_and_the_standing_counts_them()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        long icons = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Draw the icons");
        await Cast.Mona.AssignAsync(icons, Cast.Huda.Id);
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = icons, Name = "Sizes" }, Ct);
        long plain = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Plan");
        ISelectionService selections = Cast.Workspace.Server.Api<ISelectionService>(Cast.Huda.Browser);

        Assert.Equal(2, (await selections.GetStandingAsync([Cast.TaskId, icons, plain], Ct)).MissingExpectedCount);
        SelectionStatusResult completed = await selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [Cast.TaskId, icons, plain], Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        Assert.Equal(0, (await selections.GetStandingAsync([Cast.TaskId, icons, plain], Ct)).MissingExpectedCount);
        await Cast.Huda.Undo.CloseEachAsync(completed.UndoTokens, Ct);

        Assert.Equal(["Huda Karim completed Draw the icons with Sizes missing", "Huda Karim completed Sketch the hero with Copy missing"], (await WordsAsync(Cast.Mona)).Order());
        Assert.All(await ToldAsync(Cast.Mona, NoticeKind.TaskCompleted), item => Assert.Null(item.Group));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Undone)]
    public async Task The_asking_side_hears_once_which_items_a_Milestone_completed_without(HeldEnd? end)
    {
        await HandOffToHudaAsync();
        await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        await MarkMilestoneAsync(Cast.TaskId, true);

        await CompleteAndEndAsync(end);

        string[] expected = end is HeldEnd.Undone ? [] : ["Huda Karim completed Sketch the hero with Copy missing"];
        Assert.Equal(expected, await WordsAsync(Cast.Mona));
        Assert.Equal(expected, await WordsAsync(Cast.Omar));
        Assert.Empty(await WordsAsync(Cast.Huda));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, HeldEnd.Closed)]
    [InlineData(Way.HandedOver, null)]
    [InlineData(Way.HandedOver, HeldEnd.Closed)]
    [InlineData(Way.NotNeeded, null)]
    [InlineData(Way.Removed, null)]
    public async Task Nobody_hears_of_a_completed_Milestone_with_nothing_missing(Way? settled, HeldEnd? end)
    {
        await HandOffToHudaAsync();
        if (settled is { } way)
            await SettleLastAsync(await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" }), way);

        await MarkMilestoneAsync(Cast.TaskId, true);

        await CompleteAndEndAsync(end);

        Assert.Empty(await WordsAsync(Cast.Mona));
        Assert.Empty(await WordsAsync(Cast.Omar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Whether_a_held_completion_was_a_Milestones_is_as_it_was_completed(bool isMilestone)
    {
        await HandOffToHudaAsync();
        await MarkMilestoneAsync(Cast.TaskId, isMilestone);
        StatusChangeResult completed = await CompleteHeldAsync();

        await MarkMilestoneAsync(Cast.TaskId, !isMilestone);
        await Cast.Workspace.EndOfferAsync(Cast.Huda, (completed.UndoToken!.Value, HeldEnd.Closed));

        Assert.Equal(isMilestone ? [] : ["Huda Karim completed Sketch the hero, which you asked for"], await WordsAsync(Cast.Mona));
    }

    [Fact]
    public async Task The_Requester_of_a_Milestone_that_its_last_item_completes_hears_of_that_item_only()
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.ArtId);
        await Cast.Lina.AcceptAsync(Cast.TaskId, Cast.Huda.Id);
        await MarkMilestoneAsync(Cast.TaskId, true);
        long logo = await ExpectAsync(new ExpectedDeliverableForm { Name = "Logo" });
        await AskAsync(new DeliverableForm { Name = "Draft" });
        await ApproveAsync(Cast.Lina, "Draft");

        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(logo)), Ct);

        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Empty(await WordsAsync(Cast.Mona));
    }

    [Fact]
    public async Task Milestones_completed_together_with_tasks_tell_only_what_they_missed()
    {
        await HandOffToHudaAsync();
        await ExpectAsync(new ExpectedDeliverableForm { Name = "Copy" });
        long launch = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Launch");
        await Cast.Mona.AssignAsync(launch, Cast.Huda.Id);
        long plan = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Plan");
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = plan, Name = "Dates" }, Ct);
        await Cast.Mona.AssignAsync(plan, Cast.Huda.Id);
        await MarkMilestoneAsync(Cast.TaskId, true);
        await MarkMilestoneAsync(launch, true);

        SelectionStatusResult completed = await Cast.Workspace.Server.Api<ISelectionService>(Cast.Huda.Browser)
            .SetStatusAsync(new SelectionStatusForm { TaskIds = [Cast.TaskId, launch, plan], Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        Assert.Empty(await WordsAsync(Cast.Mona));
        await Cast.Huda.Undo.CloseEachAsync(completed.UndoTokens, Ct);

        Assert.Equal(["Huda Karim completed Plan with Dates missing", "Huda Karim completed Sketch the hero with Copy missing"], (await WordsAsync(Cast.Mona)).Order());
    }

    private Task MarkMilestoneAsync(long taskId, bool isMilestone) => Cast.Lina.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = taskId, IsMilestone = isMilestone }, Ct);

    private Task<StatusChangeResult> CompleteHeldAsync() =>
        Cast.Huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);

    /// <summary>Has Huda complete the task, at once for no <paramref name="end" />, else with an offer to undo that ends so.</summary>
    private async Task CompleteAndEndAsync(HeldEnd? end)
    {
        if (end is not { } ending)
        {
            await CompleteAsync(Cast.Huda, Cast.TaskId);
            return;
        }

        StatusChangeResult completed = await CompleteHeldAsync();
        Assert.Empty(await WordsAsync(Cast.Mona));
        await Cast.Workspace.EndOfferAsync(Cast.Huda, (completed.UndoToken!.Value, ending));
    }

    private async Task HandOffToHudaAsync()
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
        await Cast.Omar.HandOffAsync(Cast.TaskId, Cast.ArtId);
        await Cast.Lina.AcceptAsync(Cast.TaskId, Cast.Huda.Id);
    }

    /// <summary>Has Mona expect a Logo, which Lina approves when it is settled that way.</summary>
    private Task<long> ExpectLastAsync(Way way) =>
        ExpectAsync(new ExpectedDeliverableForm { Name = "Logo", Approver = way == Way.Approved ? ExpectedApprover.Person(Cast.Lina.Id) : null });

    private async Task SettleLastAsync(long id, Way way)
    {
        switch (way)
        {
            case Way.HandedOver:
                await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(id)), Ct);
                break;
            case Way.NotNeeded:
                await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = "Gone" }, Ct);
                break;
            case Way.Removed:
                await Expected(Cast.Mona).RemoveAsync(KeyOf(id), Ct);
                break;
            case Way.Approved:
                await AskAsync(new DeliverableForm { ExpectedId = id });
                await AnswerAsync(id, Verdict.Approve);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(way));
        }
    }

    private async Task ApproveAsync(TestWorkspace.Member reviewer, string name)
    {
        DeliverableView asked = (await DetailAsync()).Review!.Deliverables.Single(deliverable => deliverable.Name == name);
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = asked.Id, Round = 1, Revision = asked.Rounds[^1].Revision, Verdict = Verdict.Approve }, Ct);
    }

    private Task CompleteAsync(TestWorkspace.Member member, long taskId) => member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done }, Ct);

    private async Task<(WorkStatus Status, long AssigneeId)> PlaceAsync()
    {
        TaskDetail detail = await DetailAsync();
        return (detail.Status, detail.Assignee!.Id);
    }

    /// <summary>The words <paramref name="member" /> is told of completions in.</summary>
    private async Task<IReadOnlyList<string>> WordsAsync(TestWorkspace.Member member) =>
        (await ToldAsync(member, NoticeKind.TaskCompleted)).Select(item => item.Text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty)).ToList();

    /// <summary>How the last missing item stops being missing.</summary>
    public enum Way
    {
        HandedOver,
        NotNeeded,
        Removed,
        Approved,
    }
}
