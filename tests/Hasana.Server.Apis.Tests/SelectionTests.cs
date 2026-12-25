using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class SelectionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;
    private long _sketch;
    private long _ink;
    private long _paint;

    private TestWorkspace.Member Mona => _cast.Mona;

    private ISelectionService Selections => Of(Mona);

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _rules = new RuleCast(_cast);
        _sketch = await Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        _ink = await Mona.QuickAddAsync(_cast.ProjectId, "Ink");
        _paint = await Mona.QuickAddAsync(_cast.ProjectId, "Paint");
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Every_task_gets_the_status_with_an_entry_of_its_own_and_one_that_has_it_is_left_as_it_is()
    {
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.Done }, Ct);
        int inked = (await _rules.HistoryAsync(Mona, _ink)).Count;

        await Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [_sketch, _ink, _paint, _sketch], Status = WorkStatus.Done }, Ct);

        Assert.Equal([WorkStatus.Done, WorkStatus.Done, WorkStatus.Done], await StatusesAsync());
        Assert.Equal(inked, (await _rules.HistoryAsync(Mona, _ink)).Count);
        foreach (long taskId in new[] { _sketch, _paint })
            Assert.Single(await _rules.HistoryAsync(Mona, taskId), entry => entry.Kind == ActivityKind.StatusChanged);

        await Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [_sketch, _ink], Status = WorkStatus.InProgress }, Ct);
        await Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [_sketch, _paint], Status = WorkStatus.ToDo }, Ct);
        Assert.Equal([WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.ToDo], await StatusesAsync());
    }

    [Fact]
    public async Task The_standing_counts_the_tasks_completed_and_those_the_caller_follows()
    {
        await _cast.Workspace.ApproveAsync(_ink, (Mona, _cast.Sami));
        await SetAsync(WorkStatus.Done, _sketch);
        await Selections.StopFollowingAsync([_sketch, _ink, _paint], Ct);
        await Selections.FollowAsync([_paint], Ct);
        await Of(_cast.Sami).FollowAsync([_sketch], Ct);

        SelectionStanding standing = await Selections.GetStandingAsync([_sketch, _ink, _paint], Ct);

        Assert.Equal((2, 1), (standing.CompletedCount, standing.FollowedCount));
    }

    [Fact]
    public async Task A_review_and_an_open_decision_that_is_not_required_stop_Mark_complete_for_all_and_the_refusal_names_both()
    {
        await Mona.RequestApprovalAsync(_ink, _cast.Sami);
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _paint, DeciderId = _cast.Sami.Id, Question = "Which red?" }, Ct);

        SelectionRefusedException refused = await RefusedAsync(() => SetAsync(WorkStatus.Done, _sketch, _ink, _paint));

        BlockingTask[] blocking = [new(_ink, "Ink", Refusal.ReviewOrDecisionOpen), new(_paint, "Paint", Refusal.ReviewOrDecisionOpen)];
        Assert.Equal(blocking, refused.Tasks);
        Assert.Equal([WorkStatus.ToDo, WorkStatus.InReview, WorkStatus.AwaitingDecision], await StatusesAsync());
        Assert.Equal(blocking, (await Selections.GetStandingAsync([_sketch, _ink, _paint], Ct)).BlockingOf(SelectionAction.MarkComplete));

        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _paint, Status = WorkStatus.Done }, Ct);
        Assert.Equal(WorkStatus.Done, (await StatusesAsync())[2]);
    }

    [Fact]
    public async Task An_approved_task_counts_as_complete_and_stops_only_the_way_back()
    {
        await _cast.Workspace.ApproveAsync(_ink, (Mona, _cast.Sami));
        Assert.Equal(WorkStatus.Approved, (await StatusesAsync())[1]);

        await SetAsync(WorkStatus.Done, _sketch, _ink);

        Assert.Equal([WorkStatus.Done, WorkStatus.Approved, WorkStatus.ToDo], await StatusesAsync());
        SelectionRefusedException refused = await RefusedAsync(() => SetAsync(WorkStatus.ToDo, _sketch, _ink));
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.ClosedByReviewNotReopened)], refused.Tasks);
        await TestWorkspace.AssertRefusedAsync(Refusal.StatusNotSetByHand, () => SetAsync(WorkStatus.Approved, _sketch));
    }

    [Fact]
    public async Task A_task_the_person_may_not_change_or_read_stops_the_change_and_the_latter_is_not_named()
    {
        long secret = await _cast.Sami.QuickAddAsync(await _cast.Sami.CreateProjectAsync("Reorg", (_cast.ArtId, ItemVisibility.Private)), "Plan the reorg");
        ISelectionService omars = Of(_cast.Omar);

        SelectionRefusedException refused = await RefusedAsync(() => omars.SetStatusAsync(new SelectionStatusForm { TaskIds = [_sketch, secret], Status = WorkStatus.Done }, Ct));

        Assert.Equal([new BlockingTask(_sketch, "Sketch", Refusal.ProjectChangeNotAllowed), new BlockingTask(secret, null, Refusal.UnknownTask)], refused.Tasks);
        SelectionStanding standing = await omars.GetStandingAsync([_sketch, secret], Ct);
        Assert.Equal([new BlockingTask(secret, null, Refusal.UnknownTask)], standing.BlockingOf(SelectionAction.Follow));
        Assert.Equal([new BlockingTask(secret, null, Refusal.UnknownTask)], (await RefusedAsync(() => omars.FollowAsync([_sketch, secret], Ct))).Tasks);
        Assert.False((await _cast.Omar.Tasks.GetTaskAsync(_sketch, Ct)).IsFollowing);
    }

    [Fact]
    public async Task The_standing_names_each_task_with_the_path_of_its_page_in_the_order_asked()
    {
        IReadOnlyList<SelectedTaskLink> links = (await Selections.GetStandingAsync([_paint, _sketch], Ct)).Links;

        SelectedTaskLink[] expected =
        [
            new(_paint, "Paint", $"/projects/{_cast.ProjectId}?task={_paint}") { ProjectId = _cast.ProjectId },
            new(_sketch, "Sketch", $"/projects/{_cast.ProjectId}?task={_sketch}") { ProjectId = _cast.ProjectId },
        ];
        Assert.Equal(expected, links);
    }

    [Fact]
    public async Task More_tasks_than_a_Selection_holds_are_refused()
    {
        long[] tooMany = Enumerable.Range(0, 101).Select(offset => TestWorkspace.UNKNOWN_ID + offset).ToArray();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => Selections.GetStandingAsync(tooMany, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => Selections.DeleteAsync(tooMany, Ct));
        Assert.Equal(100, (await RefusedAsync(() => Selections.FollowAsync(tooMany[..100], Ct))).Tasks.Count);
    }

    [Fact]
    public async Task A_tag_goes_on_all_and_off_all_and_one_a_task_cannot_take_names_that_task()
    {
        await Mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = _ink, Name = "Hero" }, Ct);
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long villain = await Mona.QuickAddAsync(ideas, "Name the villain");
        SelectionTag hero = Assert.Single((await Selections.GetStandingAsync([_sketch, _ink, villain], Ct)).Tags);
        Assert.Equal(("Hero", 1), (hero.Tag.Name, hero.TaggedCount));
        BlockingTask[] blocking = [new(villain, "Name the villain", Refusal.TagNotOffered)];
        Assert.Equal(blocking, hero.BlockingAdd);
        Assert.Empty(hero.BlockingRemove);

        Assert.Equal(blocking, (await RefusedAsync(() => Selections.AddTagAsync(Tagging(hero, _sketch, _ink, villain), Ct))).Tasks);
        Assert.Empty(await TagsAsync(_sketch));

        await Selections.AddTagAsync(Tagging(hero, _sketch, _ink), Ct);
        Assert.Equal([hero.Tag], await TagsAsync(_sketch));
        Assert.Single(await _rules.HistoryAsync(Mona, _ink), entry => entry.Kind == ActivityKind.TagAdded);

        await Selections.RemoveTagAsync(Tagging(hero, _sketch, _ink, villain), Ct);
        Assert.Empty(await TagsAsync(_sketch));
        Assert.Empty(await TagsAsync(_ink));
    }

    [Fact]
    public async Task A_tag_that_only_a_private_project_lists_is_as_if_it_were_not_there_for_who_cannot_read_that_project()
    {
        long secret = await Mona.CreateProjectAsync("Secret sequel", (_cast.ArtId, ItemVisibility.Private));
        await Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _sketch, ProjectId = secret }, Ct);
        await Mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = _sketch, OpenedFromProjectId = secret, Name = "Falcon" }, Ct);
        await Mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = _sketch, Name = "Hero" }, Ct);
        long engineering = await _cast.Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Zaid", (engineering, TeamRole.Lead));
        foreach (long taskId in new[] { _sketch, _ink })
        {
            await Mona.AssignTeamAsync(taskId, engineering);
            await huda.AssignAsync(taskId, huda.Id);
        }

        SelectionTag falcon = (await Selections.GetStandingAsync([_sketch, _ink], Ct)).Tags.Single(tag => tag.Tag.Name == "Falcon");

        SelectionTag seen = Assert.Single((await Of(huda).GetStandingAsync([_sketch, _ink], Ct)).Tags);
        Assert.Equal(("Hero", 1), (seen.Tag.Name, seen.TaggedCount));
        BlockingTask[] blocking = [new(_sketch, "Sketch", Refusal.TagNotOffered), new(_ink, "Ink", Refusal.TagNotOffered)];
        Assert.Equal(blocking, (await RefusedAsync(() => Of(huda).AddTagAsync(Tagging(falcon, _sketch, _ink), Ct))).Tasks);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => Of(huda).RemoveTagAsync(Tagging(falcon, _sketch, _ink), Ct));
        Assert.Contains(falcon.Tag, await TagsAsync(_sketch));

        await Of(huda).RemoveTagAsync(Tagging(seen, _sketch, _ink), Ct);
        Assert.Equal([falcon.Tag], await TagsAsync(_sketch));
    }

    [Fact]
    public async Task The_standing_counts_the_tasks_that_wait_on_open_tasks_even_on_one_out_of_sight_and_names_none()
    {
        long secret = await _cast.Sami.QuickAddAsync(await _cast.Sami.CreateProjectAsync("Reorg", (_cast.ArtId, ItemVisibility.Private)), "Plan the reorg");
        IDependencyService dependencies = _cast.Workspace.Server.Api<IDependencyService>(_cast.Sami.Browser);
        await dependencies.SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = secret }, Ct);
        await dependencies.SetDependencyAsync(new DependencyForm { TaskId = _paint, OtherTaskId = _sketch }, Ct);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _paint, Status = WorkStatus.InProgress }, Ct);

        SelectionStanding standing = await Of(_cast.Omar).GetStandingAsync([_sketch, _ink, _paint], Ct);
        Assert.Equal((1, 2), (standing.WaitingToStartCount, standing.WaitingToCompleteCount));
        Assert.DoesNotContain(standing.Blocked.SelectMany(action => action.Tasks), task => task.TaskId == secret);

        await _cast.Sami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = secret, Status = WorkStatus.Done }, Ct);
        await SetAsync(WorkStatus.Done, _sketch);
        standing = await Selections.GetStandingAsync([_sketch, _ink, _paint], Ct);
        Assert.Equal((0, 0), (standing.WaitingToStartCount, standing.WaitingToCompleteCount));
    }

    [Fact]
    public async Task A_person_follows_all_and_stops_following_all()
    {
        await _cast.Omar.Followers.FollowTaskAsync(_ink, Ct);

        await Of(_cast.Omar).FollowAsync([_sketch, _ink], Ct);
        Assert.Equal((bool[])[true, true, false], await FollowingAsync());

        await Of(_cast.Omar).StopFollowingAsync([_sketch, _ink, _paint], Ct);
        Assert.Equal((bool[])[false, false, false], await FollowingAsync());
    }

    [Fact]
    public async Task Deleting_takes_the_subtasks_too_which_the_standing_counts_and_a_selected_subtask_goes_with_its_parent()
    {
        long line = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _sketch, Name = "Line" }, Ct);
        await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = line, Name = "Curve" }, Ct);
        await _cast.Sami.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _sketch, Name = "Shade" }, Ct);

        Assert.Equal(2, (await Selections.GetStandingAsync([_ink, line, _sketch], Ct)).SubtaskCount);
        await Selections.DeleteAsync([_ink, line, _sketch], Ct);

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal(["Paint"], await db.Tasks.Select(task => task.Name).ToListAsync(Ct));
        Assert.Equal(1, await db.TaskActivities.CountAsync(entry => entry.TaskId == line && entry.Kind == ActivityKind.TaskDeleted, Ct));
    }

    [Fact]
    public async Task One_task_the_person_may_not_delete_keeps_all()
    {
        long samis = await _cast.Sami.QuickAddAsync(_cast.ProjectId, "Budget");
        await _cast.Sami.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = samis, Name = "Travel" }, Ct);

        SelectionRefusedException refused = await RefusedAsync(() => Selections.DeleteAsync([_sketch, samis], Ct));

        Assert.Equal([new BlockingTask(samis, "Budget", Refusal.TaskDeleteNotAllowed)], refused.Tasks);
        SelectionStanding standing = await Selections.GetStandingAsync([_sketch, samis], Ct);
        Assert.Equal(refused.Tasks, standing.BlockingOf(SelectionAction.Delete));
        Assert.Equal(0, standing.SubtaskCount);
        Assert.Equal(1, (await Of(_cast.Sami).GetStandingAsync([samis], Ct)).SubtaskCount);
        Assert.Equal("Sketch", (await Mona.Tasks.GetTaskAsync(_sketch, Ct)).Name);
    }

    [Fact]
    public async Task Rules_run_for_each_task_changed()
    {
        await _rules.MakeAsync(("Restart", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Set(WorkStatus.Done));

        await SetAsync(WorkStatus.InProgress, _sketch, _ink);

        Assert.Equal(["Restart", "Restart"], await _rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task Two_people_who_change_the_same_tasks_in_either_order_both_finish()
    {
        ISelectionService samis = Of(_cast.Sami);

        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_ink} FOR UPDATE",
            () => SetAsync(WorkStatus.InProgress, _sketch, _ink, _paint),
            () => samis.SetStatusAsync(new SelectionStatusForm { TaskIds = [_paint, _ink, _sketch], Status = WorkStatus.InProgress }, Ct));

        Assert.Equal([WorkStatus.InProgress, WorkStatus.InProgress, WorkStatus.InProgress], await StatusesAsync());
        Assert.Single(await _rules.HistoryAsync(Mona, _ink), entry => entry.Kind == ActivityKind.StatusChanged);
    }

    private static Task<SelectionRefusedException> RefusedAsync(Func<Task> call) => Assert.ThrowsAsync<SelectionRefusedException>(call);

    private static SelectionTagForm Tagging(SelectionTag tag, params long[] taskIds) => new() { TaskIds = [.. taskIds], TagId = tag.Tag.Id };

    private ISelectionService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ISelectionService>(member.Browser);

    private Task SetAsync(WorkStatus status, params long[] taskIds) => Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [.. taskIds], Status = status }, Ct);

    private async Task<IReadOnlyList<TagSummary>> TagsAsync(long taskId) => (await Mona.Tasks.GetTaskAsync(taskId, Ct)).Tags;

    private async Task<WorkStatus[]> StatusesAsync() => [await StatusAsync(_sketch), await StatusAsync(_ink), await StatusAsync(_paint)];

    private async Task<WorkStatus> StatusAsync(long taskId) => (await Mona.Tasks.GetTaskAsync(taskId, Ct)).Status;

    private async Task<bool[]> FollowingAsync() => [await IsFollowingAsync(_sketch), await IsFollowingAsync(_ink), await IsFollowingAsync(_paint)];

    private async Task<bool> IsFollowingAsync(long taskId) => (await _cast.Omar.Tasks.GetTaskAsync(taskId, Ct)).IsFollowing;
}
