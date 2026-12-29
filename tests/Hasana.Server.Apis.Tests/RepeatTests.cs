using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Sections;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Likes;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class RepeatTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 8;
    private static readonly DateOnly DUE = new(2026, 12, 20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await AssignedAsync("Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Anyone_who_may_change_the_task_sets_changes_and_stops_a_Repeat_and_the_history_says_so()
    {
        await ClearDueAsync(_task);
        TestWorkspace.Member nora = await _workspace.AddPersonAsync("Nora Aziz");
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RepeatAsync(nora, (_task, RepeatKind.WorkingDays)));
        Assert.False((await _omar.Tasks.GetTaskAsync(_task, Ct)).CanEditRepeat);

        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] });
        TaskDetail set = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((RepeatKind.Weekly, DUE, true), (set.Repeat!.Pattern.Kind, set.Repeat.ScheduledDate, set.CanEditRepeat));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RepeatAsync(nora, (_task, RepeatKind.WorkingDays)));

        await RepeatAsync(_lina, new RepeatForm { TaskId = _task, Kind = RepeatKind.Monthly, Interval = 2 });
        await RepeatAsync(_lina, new RepeatForm { TaskId = _task, Kind = RepeatKind.Monthly, Interval = 2 });
        await RepeatAsync(_mona, (_task, null));
        await RepeatAsync(_mona, (_task, null));

        Assert.Null((await _omar.Tasks.GetTaskAsync(_task, Ct)).Repeat);
        Assert.Equal([(ActivityKind.RepeatStopped, null, null), (ActivityKind.RepeatChanged, "Weekly", "Monthly"), (ActivityKind.RepeatChanged, null, "Weekly")],
            (await ActivityAsync(_task)).Where(entry => entry.Kind is ActivityKind.RepeatChanged or ActivityKind.RepeatStopped).Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task A_Repeat_is_refused_without_a_Due_date_on_a_closed_task_and_with_a_bad_pattern()
    {
        await ClearDueAsync(_task);
        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatNeedsDueDate, () => RepeatAsync(_omar, (_task, RepeatKind.WorkingDays)));
        await DueAsync(_task, DUE);
        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatNeedsWeekdays, () => RepeatAsync(_omar, (_task, RepeatKind.Weekly)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatNeedsWeekdays, () => RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Custom, Unit = RepeatUnit.Week }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidRepeatInterval, () => RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Monthly, Interval = 0 }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidRepeatInterval, () => RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Custom, Interval = RepeatPattern.MAX_INTERVAL + 1 }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRepeatKind, () => RepeatAsync(_omar, (_task, (RepeatKind)99)));

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatOnClosedTask, () => RepeatAsync(_omar, (_task, RepeatKind.WorkingDays)));
        Assert.Null((await _omar.Tasks.GetTaskAsync(_task, Ct)).Repeat);
    }

    [Fact]
    public async Task A_Repeat_is_refused_on_a_task_above_or_below_one_that_repeats_and_two_at_once_cannot_both_win()
    {
        long child = await SubtaskAsync(_task, "Outline");
        long grandchild = await SubtaskAsync(child, "Shade");
        await DueAsync(_task, DUE);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(child, DUE), Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(grandchild, DUE), Ct);

        await RepeatAsync(_mona, (child, RepeatKind.WorkingDays));

        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatAboveOrBelow, () => RepeatAsync(_omar, (_task, RepeatKind.WorkingDays)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RepeatAboveOrBelow, () => RepeatAsync(_mona, (grandchild, RepeatKind.WorkingDays)));
        await RepeatAsync(_mona, (child, null));

        Task[] racing = [RepeatAsync(_omar, (_task, RepeatKind.WorkingDays)), RepeatAsync(_mona, (grandchild, RepeatKind.WorkingDays))];
        int refused = 0;
        foreach (Task attempt in racing)
        {
            try
            {
                await attempt;
            }
            catch (RefusedException refusal) when (refusal.Reason == Refusal.RepeatAboveOrBelow)
            {
                refused++;
            }
        }

        Assert.Equal(1, refused);
    }

    [Fact]
    public async Task A_subtask_added_while_its_parent_gets_a_Repeat_never_leaves_two_Repeats_on_the_tree()
    {
        for (int race = 0; race < RACES; race++)
        {
            long parent = await AssignedAsync($"Race {race}");
            await DueAsync(parent, DUE);

            Task parentRepeats = RefusedAsync(RepeatAsync(_mona, (parent, RepeatKind.WorkingDays)));
            Task<long> added = AddedThenRepeatedAsync(parent);
            await Task.WhenAll(parentRepeats, added);

            int repeating = 0;
            foreach (long id in new[] { parent, await added })
                repeating += (await _mona.Tasks.GetTaskAsync(id, Ct)).Repeat is null ? 0 : 1;

            Assert.Equal(1, repeating);
        }
    }

    [Fact]
    public async Task Clearing_the_Due_date_of_a_repeating_task_stops_the_Repeat_and_says_so()
    {
        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, (_task, RepeatKind.WorkingDays));

        await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, null), Ct);

        Assert.Null((await _omar.Tasks.GetTaskAsync(_task, Ct)).Repeat);
        IReadOnlyList<ActivityView> history = await ActivityAsync(_task);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.RepeatStopped);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.DueDateChanged);
    }

    [Theory]
    [InlineData(CompletionKind.Done)]
    [InlineData(CompletionKind.Approved)]
    [InlineData(CompletionKind.Rejected)]
    [InlineData(CompletionKind.Declined)]
    [InlineData(CompletionKind.Merged)]
    public async Task Completing_a_repeating_task_in_any_way_makes_its_next_copy_and_a_copy_completes_into_the_next(CompletionKind kind)
    {
        long task = await RepeatingAsync(kind);

        await CompleteAsync(task, kind);

        long copy = await CopyOfAsync(task);
        TaskDetail made = await _lina.Tasks.GetTaskAsync(copy, Ct);
        Assert.Equal((WorkStatus.ToDo, DUE.AddDays(7), RepeatKind.Weekly, DUE.AddDays(7)), (made.Status, made.DueDate, made.Repeat!.Pattern.Kind, made.Repeat.ScheduledDate));
        Assert.Null((await _lina.Tasks.GetTaskAsync(task, Ct)).Repeat);
        Assert.Contains(await ActivityAsync(task), entry => entry is { Kind: ActivityKind.NextCopyCreated, To: "Sketch the hero" });
    }

    [Fact]
    public async Task Reopening_and_completing_a_task_again_makes_no_second_copy_and_the_copy_makes_the_next_one()
    {
        long task = await RepeatingAsync(CompletionKind.Done);
        await CompleteAsync(task, CompletionKind.Done);
        long copy = await CopyOfAsync(task);

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.ToDo }, Ct);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = copy, Status = WorkStatus.Done }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(3, await db.Tasks.CountAsync(item => item.Name == "Sketch the hero" && item.Id != _task, Ct));
        long next = await CopyOfAsync(copy);
        Assert.Equal(DUE.AddDays(14), (await _omar.Tasks.GetTaskAsync(next, Ct)).DueDate);
    }

    [Fact]
    public async Task Fixed_patterns_count_from_the_scheduled_date_and_skip_past_dates_and_periodic_ones_count_from_completion()
    {
        long late = await RepeatingAsync(CompletionKind.Done, (RepeatKind.Custom, 3));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(25));
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = late, Status = WorkStatus.Done }, Ct);
        Assert.Equal(new DateOnly(2027, 1, 4), (await _omar.Tasks.GetTaskAsync(await CopyOfAsync(late), Ct)).DueDate);

        long periodic = await AssignedAsync("Water the plants");
        await DueAsync(periodic, DUE);
        await RepeatAsync(_omar, new RepeatForm { TaskId = periodic, Kind = RepeatKind.AfterCompletion, Interval = 10 });
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = periodic, Status = WorkStatus.Done }, Ct);
        Assert.Equal(new DateOnly(2027, 1, 12), (await _omar.Tasks.GetTaskAsync(await CopyOfAsync(periodic), Ct)).DueDate);
    }

    [Fact]
    public async Task A_Due_date_moved_by_hand_does_not_move_the_schedule()
    {
        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Custom, Interval = 7 });
        await DueAsync(_task, DUE.AddDays(30));

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Equal(DUE.AddDays(7), (await _omar.Tasks.GetTaskAsync(await CopyOfAsync(_task), Ct)).DueDate);
    }

    [Fact]
    public async Task A_copy_carries_what_the_task_has_at_every_depth_and_leaves_out_comments_and_reviews()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        long doing = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Doing" }, Ct);
        long before = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = doing, Name = "Before" });
        long main = await AssignedAsync("Sketch the hero", doing);
        long after = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = doing, Name = "After" });
        long ink = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = main, Name = "Ink" }, Ct);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = main, SectionId = ink, Name = "Outline" }, Ct);
        long grandchild = await SubtaskAsync(child, "Shade");
        await DueAsync(main, DUE);
        await _mona.AssignAsync(child, sara.Id);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(child, DUE.AddDays(-2)), Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(child, DUE.AddDays(-4)), Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(grandchild, DUE.AddDays(-1)), Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = grandchild, Status = WorkStatus.Done }, Ct);
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = main, Date = DUE.AddDays(-3) }, Ct);
        await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(main, DUE.AddDays(-5)), Ct);
        await _omar.DescribeAsync(main, "Draw it **big**");
        long ideas = await _mona.CreateBacklogAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = main, ProjectId = ideas }, Ct);
        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Urgent" }, Ct);
        long urgent = (await _mona.Tags.GetProjectTagsAsync(_project, Ct)).Single(tag => tag.Name == "Urgent").Id;
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = main, TagId = urgent }, Ct);
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = main, FieldId = notes, Text = "Mind the hands" }, Ct);
        await sara.Followers.FollowTaskAsync(main, Ct);
        await _workspace.Server.Api<ILikeService>(sara.Browser).SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = main, IsLiked = true }, Ct);
        await new AttachmentCalls(_workspace, _omar).UploadAsync(new AttachmentPlace { TaskId = main }, "hero.png");
        await _workspace.Server.Api<ICommentService>(_omar.Browser).AddCommentAsync(new NewCommentForm { TaskId = main, Body = "Looks good" }, Ct);
        await RepeatAsync(_omar, new RepeatForm { TaskId = main, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] });

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = main, Status = WorkStatus.Done }, Ct);

        long copyId = await CopyOfAsync(main);
        TaskDetail copy = await _omar.Tasks.GetTaskAsync(copyId, Ct);
        Assert.Equal(("Sketch the hero", WorkStatus.ToDo, "Omar Salem", "Mona Al-Saud"), (copy.Name, copy.Status, copy.Assignee!.Name, copy.Requester!.Name));
        Assert.Equal((DUE.AddDays(7), DUE.AddDays(2), DUE.AddDays(4)), (copy.DueDate, copy.StartDate, copy.RequestedDate));
        Assert.Equal((await _omar.Tasks.GetTaskAsync(main, Ct)).Description, copy.Description);
        Assert.Equal(["Ideas", "Spring release"], copy.Homes.Select(home => home.ProjectName).Order());
        Assert.Equal(["Urgent"], copy.Tags.Select(tag => tag.Name));
        Assert.Equal(["Mind the hands"], copy.Fields.Where(field => field.FieldId == notes).Select(field => field.Text));
        Assert.Contains("Sara Nasser", copy.Followers.Select(follower => follower.Name));
        Assert.Equal(["hero.png"], copy.Attachments!.Select(attachment => attachment.Name));
        Assert.Empty(await _workspace.Server.Api<ICommentService>(_omar.Browser).GetCommentsAsync(copyId, Ct));
        Assert.Equal((null, 0), (copy.Review, copy.DecisionRequests?.Count ?? 0));
        Assert.Null(copy.RequestChain);
        Assert.Equal((0, 1), (copy.Likes.Count, (await _omar.Tasks.GetTaskAsync(main, Ct)).Likes.Count));

        SectionView copiedInk = Assert.Single(copy.SubtaskSections, section => section.Name == "Ink");
        TaskRow copiedChild = Assert.Single(copiedInk.Tasks);
        TaskDetail copiedChildDetail = await _omar.Tasks.GetTaskAsync(copiedChild.Id, Ct);
        Assert.Equal(("Outline", WorkStatus.ToDo, "Sara Nasser", copyId), (copiedChildDetail.Name, copiedChildDetail.Status, copiedChildDetail.Assignee!.Name, copiedChildDetail.ParentId));
        Assert.Equal((DUE.AddDays(5), DUE.AddDays(3)), (copiedChildDetail.DueDate, copiedChildDetail.StartDate));
        TaskRow copiedGrandchild = Assert.Single(copiedChildDetail.Subtasks);
        TaskDetail copiedGrandchildDetail = await _omar.Tasks.GetTaskAsync(copiedGrandchild.Id, Ct);
        Assert.Equal(("Shade", WorkStatus.ToDo, DUE.AddDays(6)), (copiedGrandchildDetail.Name, copiedGrandchildDetail.Status, copiedGrandchildDetail.DueDate));
        Assert.Null(copiedChildDetail.Repeat);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        long[] inDoing = await db.TaskHomes.Where(home => home.ProjectId == _project && home.SectionId == doing).OrderBy(home => home.Position).Select(home => home.TaskId).ToArrayAsync(Ct);
        Assert.Equal([before, copyId, main, after], inDoing);
        TaskActivity created = await db.TaskActivities.SingleAsync(entry => entry.TaskId == copyId && entry.Kind == ActivityKind.CreatedByRepeat, Ct);
        Assert.Equal((_mona.Id, "Sketch the hero", main), (created.ActorId, created.To, created.TargetId));
        Assert.Equal(2, await db.Attachments.CountAsync(attachment => attachment.StorageKey != null && attachment.Name == "hero.png", Ct));
    }

    [Fact]
    public async Task A_copy_assigned_to_the_assignee_lands_on_top_of_Your_move_and_tells_nobody()
    {
        long older = await AssignedAsync("Older");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, new RepeatForm { TaskId = _task, Kind = RepeatKind.Custom, Interval = 7 });
        int told = (await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct)).Count + (await Inbox(_omar).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        long copy = await CopyOfAsync(_task);
        MyTasks mine = await _workspace.Server.Api<IMyWorkService>(_omar.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct);
        Assert.Equal([copy, older], mine.YourMove.Select(row => row.Task.Id));
        Assert.Equal(told, (await Inbox(_omar).GetItemsAsync(InboxQueue.Activity, Ct)).Count + (await Inbox(_omar).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count);
    }

    [Fact]
    public async Task A_copy_landing_in_an_Intake_tells_the_team_as_any_task_landing_there()
    {
        TestWorkspace.Member sami = await _workspace.AddPersonToAsync("Sami Nasr", (_engineering, TeamRole.Lead));
        long waiting = await _mona.QuickAddAsync(_project, "Triage the sketches");
        await _mona.AssignTeamAsync(waiting, _engineering);
        await DueAsync(waiting, DUE);
        await RepeatAsync(_lina, (waiting, RepeatKind.WorkingDays));
        await _lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = waiting, Status = WorkStatus.Done }, Ct);

        long copy = await CopyOfAsync(waiting);
        Assert.Contains(await Inbox(sami).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == copy && item.Kind == NoticeKind.LandedInIntake);
    }

    [Fact]
    public async Task Repeats_is_a_filter_condition()
    {
        long other = await AssignedAsync("Plain");
        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, (_task, RepeatKind.WorkingDays));

        Assert.Equal([_task], await FindAsync(new FilterCondition { Field = FilterField.Repeats, Operator = FilterOperator.Is }));
        Assert.Contains(other, await FindAsync(new FilterCondition { Field = FilterField.Repeats, Operator = FilterOperator.Is, IsNo = true }));
    }

    [Fact]
    public async Task A_Requester_who_set_a_Repeat_changes_and_stops_it_without_the_right_to_change_the_task_otherwise()
    {
        long asked = await _huda.QuickAddAsync(_project, "Weekly render");
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(asked, DUE), Ct);
        await RepeatAsync(_huda, (asked, RepeatKind.WorkingDays));
        await _huda.AssignTeamAsync(asked, _engineering);
        long theirs = await _huda.QuickAddAsync(_project, "Their sketch");
        await _huda.AssignTeamAsync(theirs, _engineering);
        await DueAsync(theirs, DUE);
        await RepeatAsync(_lina, (theirs, RepeatKind.WorkingDays));
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _huda.Id, Ct);

        await RepeatAsync(_lina, new RepeatForm { TaskId = asked, Kind = RepeatKind.Monthly });
        TaskDetail seen = await _huda.Tasks.GetTaskAsync(asked, Ct);
        Assert.Equal((false, true), (seen.CanEdit, seen.CanEditRepeat));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _huda.RenameAsync(asked, "Mine"));
        Assert.False((await _huda.Tasks.GetTaskAsync(theirs, Ct)).CanEditRepeat);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RepeatAsync(_huda, (theirs, null)));

        await RepeatAsync(_huda, new RepeatForm { TaskId = asked, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] });
        await RepeatAsync(_huda, (asked, null));
        Assert.Null((await _huda.Tasks.GetTaskAsync(asked, Ct)).Repeat);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RepeatAsync(_huda, (asked, RepeatKind.WorkingDays)));
    }

    [Fact]
    public async Task A_running_review_and_a_return_along_the_Request_chain_hold_the_next_copy_back_until_the_task_closes()
    {
        await DueAsync(_task, DUE);
        await RepeatAsync(_omar, (_task, RepeatKind.WorkingDays));
        long art = await _workspace.CreateTeamAsync("Audio");
        TestWorkspace.Member sami = await _workspace.AddPersonToAsync("Sami Nasr", (art, TeamRole.Lead));
        await _omar.HandOffAsync(_task, art);
        await sami.AssignAsync(_task, sami.Id);

        await sami.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_omar.Id] }] }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewOrDecisionOpen, () => sami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct));
        DeliverableView deliverable = Assert.Single((await sami.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);
        await _omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = 1, Verdict = Verdict.Approve }, Ct);

        TaskDetail back = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Omar Salem", false), (back.Assignee!.Name, back.Status == WorkStatus.Approved));
        Assert.NotNull(back.Repeat);
        Assert.DoesNotContain(await ActivityAsync(_task), entry => entry.Kind == ActivityKind.NextCopyCreated);

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        TaskDetail copy = await _omar.Tasks.GetTaskAsync(await CopyOfAsync(_task), Ct);
        Assert.Equal(("Omar Salem", "Mona Al-Saud", WorkStatus.ToDo), (copy.Assignee!.Name, copy.Requester!.Name, copy.Status));
        Assert.Null(copy.RequestChain);
        Assert.Null(copy.Review);
    }

    [Theory]
    [InlineData(Departure.Deactivated)]
    [InlineData(Departure.Removed)]
    [InlineData(Departure.MadeGuest)]
    public async Task A_copy_whose_assignee_left_lands_in_the_teams_Intake_with_the_date_of_the_pattern(Departure departure)
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_engineering, TeamRole.Member));
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = DUE.AddDays(-3) }, Ct);
        long child = await SubtaskAsync(_task, "Outline");
        await _mona.AssignAsync(child, sara.Id);
        await _lina.AssignAsync(_task, sara.Id);
        await DueAsync(_task, DUE);
        await RepeatAsync(_lina, new RepeatForm { TaskId = _task, Kind = RepeatKind.Custom, Interval = 7 });
        await DepartAsync(sara, departure);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        long copyId = await CopyOfAsync(_task);
        TaskDetail copy = await _lina.Tasks.GetTaskAsync(copyId, Ct);
        Assert.Equal((null, "Engineering", DUE.AddDays(7), "Mona Al-Saud"), (copy.Assignee, copy.AssigneeTeam!.Name, copy.DueDate, copy.Requester!.Name));
        Assert.Contains(await Inbox(_lina).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == copyId && item.Kind == NoticeKind.LandedInIntake);
        TaskRow copiedChild = Assert.Single(copy.Subtasks);
        Assert.Null((await _lina.Tasks.GetTaskAsync(copiedChild.Id, Ct)).Assignee);

        await _lina.AssignAsync(copyId, _omar.Id);

        Assert.Equal(DUE.AddDays(7), (await _omar.Tasks.GetTaskAsync(copyId, Ct)).DueDate);
    }

    private async Task DepartAsync(TestWorkspace.Member person, Departure departure)
    {
        ITeamService teams = _workspace.Admin.Teams;
        switch (departure)
        {
            case Departure.Deactivated:
                await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(person.Id, Ct);
                break;
            case Departure.Removed:
                await teams.RemoveMemberAsync(_engineering, person.Id, Ct);
                break;
            default:
                await teams.SetMemberAsync(new MembershipForm { TeamId = _engineering, PersonId = person.Id, Role = TeamRole.Guest }, Ct);
                break;
        }
    }

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) => _workspace.Server.Api<ITaskActivityService>(_workspace.Admin.Browser).GetActivityAsync(taskId, Ct);

    private static async Task RefusedAsync(Task attempt)
    {
        try
        {
            await attempt;
        }
        catch (RefusedException)
        {
        }
    }

    private async Task<long> AddedThenRepeatedAsync(long parent)
    {
        long subtask = await SubtaskAsync(parent, "Outline");
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(subtask, DUE), Ct);
        await RefusedAsync(RepeatAsync(_mona, (subtask, RepeatKind.WorkingDays)));
        return subtask;
    }

    private Task RepeatAsync(TestWorkspace.Member who, (long TaskId, RepeatKind? Kind) repeat) => RepeatAsync(who, new RepeatForm { TaskId = repeat.TaskId, Kind = repeat.Kind });

    private Task RepeatAsync(TestWorkspace.Member who, RepeatForm form) => who.Tasks.ChangeRepeatAsync(form, Ct);

    private Task DueAsync(long task, DateOnly due) => _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, due), Ct);

    private Task ClearDueAsync(long task) => _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, null), Ct);

    private async Task<long> AssignedAsync(string name, long? sectionId = null)
    {
        long task = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = sectionId, Name = name });
        await _mona.AssignTeamAsync(task, _engineering);
        await _lina.AcceptAsync(task, _omar.Id);
        return task;
    }

    /// <summary>A task due on <see cref="DUE" /> that repeats, as the way it will be completed needs it: in Intake to be declined or merged, else with Omar.</summary>
    private async Task<long> RepeatingAsync(CompletionKind kind, (RepeatKind Kind, int Interval)? pattern = null)
    {
        bool isInIntake = kind is CompletionKind.Declined or CompletionKind.Merged;
        long task = isInIntake ? await _mona.QuickAddAsync(_project, "Sketch the hero") : await AssignedAsync("Sketch the hero");
        if (isInIntake)
            await _mona.AssignTeamAsync(task, _engineering);

        await DueAsync(task, DUE);
        (RepeatKind repeatKind, int interval) = pattern ?? (RepeatKind.Weekly, 1);
        await RepeatAsync(_lina, new RepeatForm { TaskId = task, Kind = repeatKind, Interval = interval, Weekdays = repeatKind == RepeatKind.Weekly ? [DayOfWeek.Sunday] : [] });
        return task;
    }

    private async Task CompleteAsync(long task, CompletionKind kind)
    {
        IIntakeService intake = _workspace.Server.Api<IIntakeService>(_lina.Browser);
        switch (kind)
        {
            case CompletionKind.Done:
                await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
                break;
            case CompletionKind.Rejected:
                await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [_huda.Id] }] }, Ct);
                DeliverableView rejected = Assert.Single((await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables);
                await _huda.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = rejected.Id, Round = 1, Verdict = Verdict.Reject, Comment = "Not what we need" }, Ct);
                await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Rejected }, Ct);
                break;
            case CompletionKind.Approved:
                await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [_huda.Id] }] }, Ct);
                DeliverableView deliverable = Assert.Single((await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables);
                await _huda.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverable.Id, Round = 1, Verdict = Verdict.Approve }, Ct);
                break;
            case CompletionKind.Declined:
                await intake.DeclineAsync(new DeclineForm { TaskId = task, Reason = "Out of scope" }, Ct);
                break;
            default:
                long original = await _mona.QuickAddAsync(_project, "Draw the hero");
                await intake.MergeAsync(new MergeDuplicateForm { TaskId = task, OriginalId = original }, Ct);
                break;
        }
    }

    private Task<long> SubtaskAsync(long parent, string name) => _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = name }, Ct);

    private async Task<long> CopyOfAsync(long task)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.CreatedByRepeat && entry.TargetId == task).Select(entry => entry.TaskId).SingleAsync(Ct);
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private async Task<long[]> FindAsync(FilterCondition condition) =>
        (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();

    public enum CompletionKind
    {
        Done,

        Approved,

        Rejected,

        Declined,

        Merged,
    }

    public enum Departure
    {
        Deactivated,

        Removed,

        MadeGuest,
    }
}
