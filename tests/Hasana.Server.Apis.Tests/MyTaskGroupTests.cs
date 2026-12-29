using Hasana.Application.Agents;
using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.MyWork;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a person's My Tasks groups their tasks: Recently assigned, then their own sections, each with what is their move and its two folds.</summary>
public sealed class MyTaskGroupTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lead = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        (Team art, Person mona, Person sara, Person lead) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            return (
                artTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Sara Nasser", (artTeam, TeamRole.Member)),
                seed.Person("Tariq Mansour", (artTeam, TeamRole.Lead)));
        });
        _art = art.Id;
        _mona = _workspace.MemberFor(mona);
        _sara = _workspace.MemberFor(sara);
        _lead = _workspace.MemberFor(lead);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Everything_is_in_Recently_assigned_for_a_person_with_no_sections()
    {
        long open = await OwnAsync("Sketch");
        long waiting = await OwnAsync("Reviewed");
        await _mona.RequestApprovalAsync(waiting, _sara);
        long done = await OwnAsync("Done");
        await SetStatusAsync(done, WorkStatus.Done);

        MyTaskGroup only = Assert.Single((await MineAsync(_mona)).Groups);

        Assert.Equal((null, null), (only.SectionId, only.Name));
        Assert.Equal([open], Ids(only.YourMove));
        Assert.Equal([waiting], Ids(only.WaitingOnOthers));
        Assert.Equal([done], Ids(only.CompletedThisWeek));
        Assert.Empty(only.OpenFolds);
    }

    [Fact]
    public async Task Own_sections_follow_Recently_assigned_and_hold_what_is_dragged_into_them_until_they_are_removed()
    {
        long first = await OwnAsync("First");
        long second = await OwnAsync("Second");
        long third = await OwnAsync("Third");
        long later = await AddSectionAsync(_mona, "Later");
        long someday = await AddSectionAsync(_mona, "Someday");

        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = first, SectionId = later });
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = second, SectionId = later, BeforeTaskId = first });

        await AssertYourMoveAsync(_mona, (null, [third]), ("Later", [second, first]), ("Someday", []));
        Assert.Equal([third, second, first], Ids((await MineAsync(_mona)).YourMove));

        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = second, BeforeTaskId = third });
        await AssertYourMoveAsync(_mona, (null, [second, third]), ("Later", [first]), ("Someday", []));

        await Work(_mona).RenameSectionAsync(new RenameMyTaskSectionForm { SectionId = someday, Name = "Next month" }, Ct);
        await Work(_mona).RemoveSectionAsync(later, Ct);

        MyTasks mine = await MineAsync(_mona);
        Assert.Equal([null, "Next month"], mine.Groups.Select(group => group.Name));
        Assert.Equal(new[] { first, second, third }.Order(), Ids(mine.Groups[0].YourMove).Order());
    }

    [Fact]
    public async Task Nobody_sees_or_changes_another_persons_sections_and_folds_admins_included()
    {
        long task = await _sara.QuickAddOwnAsync(_project, "Sketch");
        long monas = await AddSectionAsync(_mona, "Later");
        await FoldAsync(_mona, new FoldMyTasksForm { SectionId = monas, Fold = MyTaskFoldKind.WaitingOnOthers, IsOpen = true });

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => MoveAsync(_sara, new MoveMyTaskForm { TaskId = task, SectionId = monas }));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName, () => AddSectionAsync(_mona, " "));
        foreach (TestWorkspace.Member other in new[] { _sara, _workspace.Admin })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(other).RenameSectionAsync(new RenameMyTaskSectionForm { SectionId = monas, Name = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(other).RemoveSectionAsync(monas, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => FoldAsync(other, new FoldMyTasksForm { SectionId = monas, Fold = MyTaskFoldKind.WaitingOnOthers }));
            MyTaskGroup only = Assert.Single((await MineAsync(other)).Groups);
            Assert.Equal((null, 0), (only.SectionId, only.OpenFolds.Count));
        }

        MyTaskGroup later = await GroupAsync(_mona, "Later");
        Assert.Equal([MyTaskFoldKind.WaitingOnOthers], later.OpenFolds);
    }

    [Fact]
    public async Task Each_fold_stays_as_the_person_left_it_and_only_they_are_told()
    {
        long later = await AddSectionAsync(_mona, "Later");
        ChangeSignal mona = new();
        ChangeSignal sara = new();
        await using IAsyncDisposable monaWatch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _mona.Id), mona.SignalAsync);
        await using IAsyncDisposable saraWatch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), sara.SignalAsync);

        await FoldAsync(_mona, new FoldMyTasksForm { SectionId = later, Fold = MyTaskFoldKind.CompletedThisWeek, IsOpen = true });
        await mona.WaitAsync();
        FoldMyTasksForm opening = new() { Fold = MyTaskFoldKind.WaitingOnOthers, IsOpen = true };
        await Task.WhenAll(FoldAsync(_mona, opening), FoldAsync(_mona, opening));

        MyTasks mine = await MineAsync(_mona);
        Assert.Equal([MyTaskFoldKind.WaitingOnOthers], mine.Groups[0].OpenFolds);
        Assert.Equal([MyTaskFoldKind.CompletedThisWeek], mine.Groups[1].OpenFolds);
        await sara.AssertNoneAsync();

        await FoldAsync(_mona, new FoldMyTasksForm { Fold = MyTaskFoldKind.WaitingOnOthers });
        Assert.Empty((await MineAsync(_mona)).Groups[0].OpenFolds);

        await Work(_mona).RemoveSectionAsync(later, Ct);
        Assert.Empty(Assert.Single((await MineAsync(_mona)).Groups).OpenFolds);
    }

    [Fact]
    public async Task A_waiting_task_stays_in_its_section_and_comes_back_on_top_of_it_marked_until_it_is_moved()
    {
        long sketch = await OwnAsync("Sketch");
        long ink = await OwnAsync("Ink");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = ink, SectionId = later });
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        await AskSaraAsync(sketch);
        MyTaskGroup waiting = await GroupAsync(_mona, "Later");
        Assert.Equal([ink], Ids(waiting.YourMove));
        Assert.Equal([sketch], Ids(waiting.WaitingOnOthers));
        Assert.Equal([new WaitedOn("Sara Nasser")], waiting.WaitingOnOthers[0].WaitsOn);

        await AnswerAsync(_sara, sketch);
        MyTaskGroup back = await GroupAsync(_mona, "Later");
        Assert.Equal([(sketch, true), (ink, false)], back.YourMove.Select(row => (row.Task.Id, row.IsBack)));
        Assert.Empty(back.YourMove[0].WaitsOn);

        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        Assert.Equal([(ink, false), (sketch, false)], (await GroupAsync(_mona, "Later")).YourMove.Select(row => (row.Task.Id, row.IsBack)));

        await AskSaraAsync(sketch);
        await AnswerAsync(_sara, sketch);
        await AskSaraAsync(sketch);
        Assert.False(Assert.Single((await GroupAsync(_mona, "Later")).WaitingOnOthers).IsBack);
    }

    [Fact]
    public async Task A_waiting_task_names_the_people_teams_and_tasks_it_waits_on_and_no_task_its_reader_may_not_read()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (legal, TeamRole.Lead));
        long hidden = await lina.CreateProjectAsync("Secret", (legal, ItemVisibility.Private));
        long secret = await lina.QuickAddAsync(hidden, "Contract");
        long open = await _sara.QuickAddOwnAsync(_project, "Rig");
        long task = await _sara.QuickAddAsync(_project, "Poster");
        await _sara.AssignTeamAsync(task, _art);
        await _workspace.Server.Api<IIntakeService>(_lead.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);
        await _lead.AcceptAsync(task, _mona.Id);
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = task, OtherTaskId = open }, Ct);
        await _workspace.Server.Api<IDependencyService>(lina.Browser).SetDependencyAsync(new DependencyForm { TaskId = task, OtherTaskId = secret }, Ct);
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { Name = "Art", ReviewerIds = [_lead.Id] }, new DeliverableForm { Name = "Terms", TeamId = legal }] }, Ct);

        MyTaskRow waiting = Assert.Single((await MineAsync(_mona)).WaitingOnOthers);

        Assert.Equal([null, "Legal", "Rig", "Sara Nasser", "Tariq Mansour"], waiting.WaitsOn.Select(waited => waited.Name).Order());
        Assert.Equal([new WaitedOn("Rig", open)], waiting.WaitsOn.Where(waited => waited.TaskId is not null));
    }

    [Fact]
    public async Task A_waiting_task_lists_a_private_task_after_the_readable_ones_by_name_whichever_is_older()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (legal, TeamRole.Lead));
        long hidden = await lina.CreateProjectAsync("Secret", (legal, ItemVisibility.Private));
        long older = await lina.QuickAddAsync(hidden, "Contract");
        long rig = await _sara.QuickAddOwnAsync(_project, "Rig");
        long ink = await _sara.QuickAddOwnAsync(_project, "Ink");
        long newer = await lina.QuickAddAsync(hidden, "Annex");
        long[] waiting = [await OwnAsync("Poster"), await OwnAsync("Banner")];
        foreach ((long task, long secret) in waiting.Zip([older, newer]))
        {
            foreach ((TestWorkspace.Member member, long blocking) in new[] { (_mona, rig), (_mona, ink), (lina, secret) })
                await _workspace.Server.Api<IDependencyService>(member.Browser).SetDependencyAsync(new DependencyForm { TaskId = task, OtherTaskId = blocking }, Ct);
        }

        IReadOnlyList<MyTaskRow> rows = (await MineAsync(_mona)).WaitingOnOthers;

        Assert.Equal(waiting.Order(), rows.Select(row => row.Task.Id).Order());
        Assert.All(rows, row => Assert.Equal([new WaitedOn("Ink", ink), new WaitedOn("Rig", rig), new WaitedOn(null)], row.WaitsOn));
    }

    [Fact]
    public async Task A_completed_task_stays_in_its_section_for_7_days_and_goes_on_top_of_it_when_reopened()
    {
        long sketch = await OwnAsync("Sketch");
        long ink = await OwnAsync("Ink");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = ink, SectionId = later });
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        await SetStatusAsync(sketch, WorkStatus.Done);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(6));
        MyTaskGroup done = await GroupAsync(_mona, "Later");
        Assert.Equal([ink], Ids(done.YourMove));
        Assert.Equal([sketch], Ids(done.CompletedThisWeek));

        await SetStatusAsync(sketch, WorkStatus.InProgress);
        MyTaskGroup reopened = await GroupAsync(_mona, "Later");
        Assert.Equal([sketch, ink], Ids(reopened.YourMove));
        Assert.Empty(reopened.CompletedThisWeek);

        await SetStatusAsync(sketch, WorkStatus.Done);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(8));
        Assert.Empty((await MineAsync(_mona)).CompletedThisWeek);
        await SetStatusAsync(sketch, WorkStatus.InProgress);
        await AssertYourMoveAsync(_mona, (null, [sketch]), ("Later", [ink]));
    }

    [Fact]
    public async Task Undoing_a_completion_or_a_reassignment_leaves_the_task_in_its_section()
    {
        long sketch = await OwnAsync("Sketch");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        StatusChangeResult completed = await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        await _mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Later", [sketch]));

        AssignmentChangeResult given = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = sketch, PersonId = _sara.Id, IsNoticeHeld = true }, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Later", []));
        await _mona.Undo.UndoAsync(given.UndoToken!.Value, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Later", [sketch]));
    }

    [Fact]
    public async Task Undoing_a_later_change_of_a_task_that_was_given_away_does_not_give_its_old_section_back()
    {
        long sketch = await OwnAsync("Sketch");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        await _mona.AssignAsync(sketch, _sara.Id);

        StatusChangeResult completed = await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        await _sara.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        await _sara.AssignAsync(sketch, _mona.Id);

        await AssertYourMoveAsync(_mona, (null, [sketch]), ("Later", []));
    }

    [Fact]
    public async Task Undoing_a_routing_between_Intakes_does_not_give_an_earlier_keeper_their_section_back()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        long sketch = await OwnAsync("Sketch");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        await _lead.AssignTeamAsync(sketch, _art);

        AssignmentChangeResult routed = await _lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = sketch, TeamId = copy, IsNoticeHeld = true }, Ct);
        await _lead.Undo.UndoAsync(routed.UndoToken!.Value, Ct);
        await _lead.AcceptAsync(sketch, _mona.Id);

        await AssertYourMoveAsync(_mona, (null, [sketch]), ("Later", []));
    }

    [Fact]
    public async Task Undoing_a_completion_gives_a_decider_whose_decision_it_ended_their_section_back()
    {
        long sketch = await OwnAsync("Sketch");
        await AskSaraAsync(sketch);
        long later = await AddSectionAsync(_sara, "Later");
        await MoveAsync(_sara, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        StatusChangeResult completed = await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        await AssertYourMoveAsync(_sara, (null, []), ("Later", []));
        await _mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        await AssertYourMoveAsync(_sara, (null, []), ("Later", [sketch]));
    }

    [Fact]
    public async Task A_task_given_away_and_back_comes_to_the_top_of_Recently_assigned()
    {
        long sketch = await OwnAsync("Sketch");
        long ink = await OwnAsync("Ink");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        await _mona.AssignAsync(sketch, _sara.Id);
        Step();
        await _sara.AssignAsync(sketch, _mona.Id);

        await AssertYourMoveAsync(_mona, (null, [sketch, ink]), ("Later", []));
    }

    [Fact]
    public async Task An_answered_review_asked_again_comes_to_the_reviewers_Recently_assigned()
    {
        long sketch = await OwnAsync("Sketch");
        await _mona.RequestApprovalAsync(sketch, _sara);
        long later = await AddSectionAsync(_sara, "Later");
        await MoveAsync(_sara, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        await AssertYourMoveAsync(_sara, (null, []), ("Later", [sketch]));
        long deliverable = await _mona.FirstDeliverableIdAsync(sketch);

        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = sketch, DeliverableId = deliverable, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);
        Step();
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = sketch, DeliverableId = deliverable }, Ct);

        await AssertYourMoveAsync(_sara, (null, [sketch]), ("Later", []));
    }

    [Fact]
    public async Task A_reviewer_asked_again_after_their_deliverable_was_removed_has_the_task_in_Recently_assigned()
    {
        long sketch = await OwnAsync("Sketch");
        DeliverableForm terms = new() { Name = "Terms", ReviewerIds = [_lead.Id] };
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = sketch, Deliverables = [terms, new DeliverableForm { Name = "Art", ReviewerIds = [_sara.Id] }] }, Ct);
        long later = await AddSectionAsync(_sara, "Later");
        await MoveAsync(_sara, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        terms.Id = (await _mona.Tasks.GetTaskAsync(sketch, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == "Terms").Id;

        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = sketch, Deliverables = [terms] }, Ct);
        await AssertYourMoveAsync(_sara, (null, []), ("Later", []));
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = sketch, Deliverables = [terms, new DeliverableForm { Name = "Ink", ReviewerIds = [_sara.Id] }] }, Ct);

        await AssertYourMoveAsync(_sara, (null, [sketch]), ("Later", []));
    }

    [Theory]
    [InlineData(Reaching.RoutedReview)]
    [InlineData(Reaching.RoutedDecision)]
    [InlineData(Reaching.HandedReview)]
    [InlineData(Reaching.AddedReviewer)]
    [InlineData(Reaching.ChangedDecider)]
    public async Task An_answer_that_reaches_a_person_after_it_was_asked_puts_its_task_on_top_for_them(Reaching reaching)
    {
        long asked = await OwnAsync("Asked");
        bool isDecision = reaching is Reaching.RoutedDecision or Reaching.ChangedDecider;
        bool isRouted = reaching is Reaching.RoutedReview or Reaching.RoutedDecision;
        DeliverableForm deliverable = new() { ReviewerIds = isRouted ? [] : [_lead.Id], TeamId = isRouted ? _art : null };
        DecisionRequestForm request = new() { TaskId = asked, Question = "Which?", DeciderId = isRouted ? null : _lead.Id, TeamId = isRouted ? _art : null };
        await (isDecision ? _mona.DecisionRequests.AskAsync(request, Ct) : _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = asked, Deliverables = [deliverable] }, Ct));
        Step();
        long own = await _sara.QuickAddOwnAsync(_project, "Own");
        await AssertYourMoveAsync(_sara, (null, [own]));
        Step();

        TaskDetail view = await _mona.Tasks.GetTaskAsync(asked, Ct);
        deliverable.Id = view.Review?.Deliverables[0].Id;
        request.DecisionRequestId = view.DecisionRequests?.SingleOrDefault()?.Id;
        deliverable.ReviewerIds = [_lead.Id, _sara.Id];
        request.DeciderId = _sara.Id;
        await (reaching switch
        {
            Reaching.RoutedReview => _lead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = asked, DeliverableId = deliverable.Id!.Value, TargetId = _sara.Id }, Ct),
            Reaching.RoutedDecision => _lead.DecisionRequests.RouteAsync(new RouteDecisionForm { TaskId = asked, DecisionRequestId = request.DecisionRequestId!.Value, TargetId = _sara.Id }, Ct),
            Reaching.HandedReview => _lead.Reviews.HandAsync(new HandReviewForm { TaskId = asked, DeliverableId = deliverable.Id!.Value, TargetId = _sara.Id }, Ct),
            Reaching.AddedReviewer => _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = asked, Deliverables = [deliverable] }, Ct),
            _ => _mona.DecisionRequests.ChangeAsync(request, Ct),
        });

        await AssertYourMoveAsync(_sara, (null, [asked, own]));
    }

    [Fact]
    public async Task What_a_team_is_asked_goes_on_top_for_each_person_who_comes_to_answer_for_it_the_last_asked_first()
    {
        long copy = await _workspace.CreateTeamAsync("Copy", _art);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Lead));
        long first = await OwnAsync("First");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = first, Question = "Which?", TeamId = copy }, Ct);
        long second = await OwnAsync("Second");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = second, Deliverables = [new DeliverableForm { TeamId = copy }] }, Ct);
        Step();
        long leads = await _lead.QuickAddOwnAsync(_project, "Lead's own");
        await AssertYourMoveAsync(_lead, (null, [leads]));
        Step();

        await SeatAsync(lina, (copy, TeamRole.Member));
        await AssertYourMoveAsync(_lead, (null, [second, first, leads]));
        await AssertYourMoveAsync(lina, (null, []));
        Step();
        long linas = await _lead.QuickAddAsync(_project, "Lina's own");
        await SeatAsync(lina, (_art, TeamRole.Member));
        await _lead.AssignAsync(linas, lina.Id);
        await AssertYourMoveAsync(lina, (null, [linas]));
        Step();

        await SeatAsync(lina, (copy, TeamRole.Lead));
        await AssertYourMoveAsync(lina, (null, [second, first, linas]));
        await AssertYourMoveAsync(_lead, (null, [leads]));
    }

    [Fact]
    public async Task A_seat_that_answers_for_no_team_or_for_another_team_waits_on_nobody_who_keeps_a_teams_answer()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Lead));
        long sketch = await OwnAsync("Sketch");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = sketch, Question = "Which?", TeamId = copy }, Ct);
        long later = await AddSectionAsync(lina, "Later");
        await MoveAsync(lina, new MoveMyTaskForm { TaskId = sketch, SectionId = later });

        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {lina.Id} FOR NO KEY UPDATE", Ct);
        await SeatAsync(_sara, (copy, TeamRole.Member)).WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, Ct);
        await SeatAsync(_sara, (legal, TeamRole.Lead)).WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, Ct);
        await held.RollbackAsync(Ct);

        await AssertYourMoveAsync(lina, (null, []), ("Later", [sketch]));
    }

    [Fact]
    public async Task A_team_answer_that_stops_and_starts_again_being_a_leads_comes_to_their_Recently_assigned()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Lead));
        long sketch = await OwnAsync("Sketch");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = sketch, Question = "Which?", TeamId = copy }, Ct);
        long later = await AddSectionAsync(lina, "Later");
        await MoveAsync(lina, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        await AssertYourMoveAsync(lina, (null, []), ("Later", [sketch]));

        await SeatAsync(lina, (copy, TeamRole.Member));
        await AssertYourMoveAsync(lina, (null, []), ("Later", []));
        await SeatAsync(lina, (copy, TeamRole.Lead));

        await AssertYourMoveAsync(lina, (null, [sketch]), ("Later", []));
    }

    [Fact]
    public async Task A_newly_asked_answer_puts_its_task_on_top_of_the_section_it_is_in_and_a_new_task_on_top_of_Recently_assigned()
    {
        long own = await _sara.QuickAddOwnAsync(_project, "Own");
        long asked = await OwnAsync("Asked");
        await AskSaraAsync(asked);
        long later = await AddSectionAsync(_sara, "Later");
        await MoveAsync(_sara, new MoveMyTaskForm { TaskId = asked, SectionId = later });
        await MoveAsync(_sara, new MoveMyTaskForm { TaskId = own, SectionId = later });
        Step();

        await AskSaraAsync(own);
        await AssertYourMoveAsync(_sara, (null, []), ("Later", [own, asked]));
        Step();
        await _mona.RequestApprovalAsync(asked, _sara);
        await AssertYourMoveAsync(_sara, (null, []), ("Later", [asked, own]));

        long first = await _sara.QuickAddOwnAsync(_project, "First");
        Step();
        long second = await OwnAsync("Second");
        await AskSaraAsync(second);
        await AssertYourMoveAsync(_sara, (null, [second, first]), ("Later", [asked, own]));
    }

    [Fact]
    public async Task A_task_moved_into_a_section_while_it_is_given_away_does_not_come_back_to_that_section()
    {
        long sketch = await OwnAsync("Sketch");
        long later = await AddSectionAsync(_mona, "Later");

        await _workspace.WhileHeldAsync($"SELECT 1 FROM people WHERE id = {_mona.Id} FOR UPDATE",
            () => TestWorkspace.OutcomeAsync(() => MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later })),
            () => _lead.AssignAsync(sketch, _sara.Id));
        await _lead.AssignAsync(sketch, _mona.Id);

        await AssertYourMoveAsync(_mona, (null, [sketch]), ("Later", []));
    }

    [Fact]
    public async Task A_task_placed_in_a_section_added_while_My_Tasks_are_read_is_shown_in_Recently_assigned()
    {
        long sketch = await OwnAsync("Sketch");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch });
        MyTasks? read = null;

        await _workspace.WhileHeldAsync($"""
                LOCK TABLE my_task_places IN ACCESS EXCLUSIVE MODE;
                INSERT INTO my_task_sections (person_id, name, position) VALUES ({_mona.Id}, 'Later', 1);
                UPDATE my_task_places SET section_id = (SELECT max(id) FROM my_task_sections) WHERE task_id = {sketch}
                """, async () => read = await MineAsync(_mona));

        Assert.Equal([sketch], Ids(Assert.Single(read!.Groups).YourMove));
        await AssertYourMoveAsync(_mona, (null, []), ("Later", [sketch]));
    }

    [Fact]
    public async Task Removing_a_section_moves_its_waiting_and_completed_tasks_to_the_folds_of_Recently_assigned()
    {
        long waiting = await OwnAsync("Waiting");
        long done = await OwnAsync("Done");
        long later = await AddSectionAsync(_mona, "Later");
        foreach (long task in new[] { waiting, done })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later });

        await AskSaraAsync(waiting);
        await SetStatusAsync(done, WorkStatus.Done);
        MyTaskGroup before = await GroupAsync(_mona, "Later");
        Assert.Equal([waiting], Ids(before.WaitingOnOthers));
        Assert.Equal([done], Ids(before.CompletedThisWeek));

        await Work(_mona).RemoveSectionAsync(later, Ct);

        MyTaskGroup recent = Assert.Single((await MineAsync(_mona)).Groups);
        Assert.Empty(recent.YourMove);
        Assert.Equal([waiting], Ids(recent.WaitingOnOthers));
        Assert.Equal([done], Ids(recent.CompletedThisWeek));
    }

    [Fact]
    public async Task An_agent_is_told_the_section_of_each_task_in_the_order_of_My_Tasks()
    {
        long sketch = await OwnAsync("Sketch");
        long ink = await OwnAsync("Ink");
        long paint = await OwnAsync("Paint");
        long later = await AddSectionAsync(_mona, "Later");
        foreach (long task in new[] { sketch, paint })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later });

        await AskSaraAsync(paint);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadOnly)).AccessToken);

        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } });

        Assert.Equal([(ink, "Recently assigned", AgentMyTasksPart.YourMove), (sketch, "Later", AgentMyTasksPart.YourMove), (paint, "Later", AgentMyTasksPart.WaitingOnOthers)],
            listed.Items.Select(row => (row.Id, row.Section, row.Part!.Value)));
        Assert.Equal([sketch, paint], ListedIds(await Work(_mona).GetMyTasksAsync(new MyTasksQuery { Offset = 1, Count = 2 }, Ct)));
    }

    [Fact]
    public async Task Undoing_a_removal_puts_the_section_its_place_its_folds_and_its_tasks_back_apart_from_those_moved_to_another_group_since()
    {
        long kept = await OwnAsync("Kept");
        long moved = await OwnAsync("Moved");
        long waiting = await OwnAsync("Waiting");
        long done = await OwnAsync("Done");
        long first = await AddSectionAsync(_mona, "First");
        long later = await AddSectionAsync(_mona, "Later");
        await AddSectionAsync(_mona, "Last");
        foreach (long task in new[] { kept, moved, waiting, done })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later });

        await AskSaraAsync(waiting);
        await SetStatusAsync(done, WorkStatus.Done);
        await FoldAsync(_mona, new FoldMyTasksForm { SectionId = later, Fold = MyTaskFoldKind.WholeGroup });

        await Work(_mona).RemoveSectionAsync(later, Ct);
        await AssertYourMoveAsync(_mona, (null, [kept, moved]), ("First", []), ("Last", []));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => MoveAsync(_mona, new MoveMyTaskForm { TaskId = kept, SectionId = later }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(_mona).RemoveSectionAsync(later, Ct));
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = moved, SectionId = first, IsOnTop = true });
        await AssertYourMoveAsync(_mona, (null, [kept]), ("First", [moved]), ("Last", []));

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => Work(_sara).RestoreSectionAsync(later, Ct));
        await Work(_mona).RestoreSectionAsync(later, Ct);

        await AssertYourMoveAsync(_mona, (null, []), ("First", [moved]), ("Later", [kept]), ("Last", []));
        MyTaskGroup restored = await GroupAsync(_mona, "Later");
        Assert.Equal([waiting], Ids(restored.WaitingOnOthers));
        Assert.Equal([done], Ids(restored.CompletedThisWeek));
        Assert.True(restored.IsFolded);
    }

    [Fact]
    public async Task A_task_of_a_removed_section_that_was_only_reordered_goes_back_with_the_section()
    {
        long ink = await OwnAsync("Ink");
        long sketch = await OwnAsync("Sketch");
        long waiting = await OwnAsync("Waiting");
        long waitingToo = await OwnAsync("Waiting too");
        long done = await OwnAsync("Done");
        long other = await OwnAsync("Other");
        long later = await AddSectionAsync(_mona, "Later");
        foreach (long task in new[] { ink, sketch, waiting, waitingToo, done })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later });

        await AskSaraAsync(waiting);
        await AskSaraAsync(waitingToo);
        await SetStatusAsync(done, WorkStatus.Done);
        await Work(_mona).RemoveSectionAsync(later, Ct);

        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, BeforeTaskId = ink });
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = waitingToo, BeforeTaskId = waiting });
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = done });
        await Work(_mona).RestoreSectionAsync(later, Ct);

        await AssertYourMoveAsync(_mona, (null, [other]), ("Later", [sketch, ink]));
        MyTaskGroup restored = await GroupAsync(_mona, "Later");
        Assert.Equal([waitingToo, waiting], Ids(restored.WaitingOnOthers));
        Assert.Equal([done], Ids(restored.CompletedThisWeek));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Moving_a_task_leaves_the_places_of_those_that_wait_or_are_completed_as_they_were(bool isWaitingMoved)
    {
        long done = await OwnAsync("Done");
        long last = await OwnAsync("Last");
        long asked = await OwnAsync("Out");
        long first = await OwnAsync("First");
        long moved = await OwnAsync("Moved");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = done, BeforeTaskId = last });
        await AssertYourMoveAsync(_mona, (null, [moved, first, asked, done, last]), ("Later", []));

        await AskSaraAsync(asked);
        if (isWaitingMoved)
            await AskSaraAsync(moved);
        StatusChangeResult completed = await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done, IsNoticeHeld = true }, Ct);
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = moved, SectionId = later, IsOnTop = true });
        await _mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        await WithdrawAsync(asked);

        await AssertYourMoveAsync(_mona, (null, [first, asked, done, last]), ("Later", isWaitingMoved ? [] : [moved]));
        Assert.All((await MineAsync(_mona)).YourMove, row => Assert.False(row.IsBack));
    }

    [Fact]
    public async Task A_removal_can_be_undone_for_5_minutes_and_the_section_is_then_deleted()
    {
        long sketch = await OwnAsync("Sketch");
        long later = await AddSectionAsync(_mona, "Later");
        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = sketch, SectionId = later });
        await Work(_mona).RemoveSectionAsync(later, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await Work(_mona).RestoreSectionAsync(later, Ct);
        await Work(_mona).RemoveSectionAsync(later, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));

        await ExpireAsync(later);
        await Work(_mona).RestoreSectionAsync(later, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Later", [sketch]));

        await ExpireAsync(later);
        await AssertYourMoveAsync(_mona, (null, []), ("Later", [sketch]));

        await Work(_mona).RemoveSectionAsync(later, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => Work(_mona).RestoreSectionAsync(later, Ct));
        await ExpireAsync(later);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.MyTaskSections.AnyAsync(section => section.Id == later, Ct));
        await AssertYourMoveAsync(_mona, (null, [sketch]));
    }

    [Fact]
    public async Task A_person_keeps_at_most_50_sections_of_which_two_may_share_a_name()
    {
        long first = await AddSectionAsync(_mona, "Later");
        await Task.WhenAll(Enumerable.Range(0, 48).Select(_ => AddSectionAsync(_mona, "Later")));

        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => TestWorkspace.OutcomeAsync(() => AddSectionAsync(_mona, "Later"))));
        Assert.Equal([null, Refusal.TooManyMyTaskSections], outcomes.Order());
        Assert.Equal(51, (await MineAsync(_mona)).Groups.Count);

        await Work(_mona).RemoveSectionAsync(first, Ct);
        await AddSectionAsync(_mona, "Another");
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyMyTaskSections, () => Work(_mona).RestoreSectionAsync(first, Ct));
        await AddSectionAsync(_sara, "Later");
    }

    [Fact]
    public async Task Sections_are_reordered_by_places_and_only_by_their_person()
    {
        long later = await AddSectionAsync(_mona, "Later");
        await AddSectionAsync(_mona, "Someday");
        long now = await AddSectionAsync(_mona, "Now");

        await Work(_mona).MoveSectionAsync(new MoveMyTaskSectionForm { SectionId = now, Places = -2 }, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Now", []), ("Later", []), ("Someday", []));

        await Work(_mona).MoveSectionAsync(new MoveMyTaskSectionForm { SectionId = later, Places = 7 }, Ct);
        await AssertYourMoveAsync(_mona, (null, []), ("Now", []), ("Someday", []), ("Later", []));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Work(_sara).MoveSectionAsync(new MoveMyTaskSectionForm { SectionId = later, Places = -1 }, Ct));
    }

    [Fact]
    public async Task A_folded_group_stays_folded_until_it_is_opened_Recently_assigned_among_them()
    {
        long later = await AddSectionAsync(_mona, "Later");
        foreach (long? section in new long?[] { null, later })
            await FoldAsync(_mona, new FoldMyTasksForm { SectionId = section, Fold = MyTaskFoldKind.WholeGroup });

        MyTasks folded = await MineAsync(_mona);
        Assert.All(folded.Groups, group => Assert.Equal((true, 0), (group.IsFolded, group.OpenFolds.Count)));

        await FoldAsync(_mona, new FoldMyTasksForm { Fold = MyTaskFoldKind.WholeGroup, IsOpen = true });
        Assert.Equal([false, true], (await MineAsync(_mona)).Groups.Select(group => group.IsFolded));
    }

    [Fact]
    public async Task An_open_task_moved_to_a_section_goes_on_top_of_it_and_a_completed_one_stands_by_when_it_closed()
    {
        long first = await OwnAsync("First");
        long second = await OwnAsync("Second");
        long waitingFirst = await OwnAsync("Waiting first");
        long waitingSecond = await OwnAsync("Waiting second");
        long doneFirst = await OwnAsync("Done first");
        long doneLast = await OwnAsync("Done last");
        long later = await AddSectionAsync(_mona, "Later");
        await AskSaraAsync(waitingFirst);
        await AskSaraAsync(waitingSecond);
        await SetStatusAsync(doneFirst, WorkStatus.Done);
        Step();
        await SetStatusAsync(doneLast, WorkStatus.Done);

        foreach (long task in new[] { first, second, waitingFirst, waitingSecond, doneLast, doneFirst })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later, IsOnTop = true });

        MyTaskGroup moved = await GroupAsync(_mona, "Later");
        Assert.Equal([second, first], Ids(moved.YourMove));
        Assert.Equal([waitingSecond, waitingFirst], Ids(moved.WaitingOnOthers));
        Assert.Equal([doneLast, doneFirst], Ids(moved.CompletedThisWeek));

        await MoveAsync(_mona, new MoveMyTaskForm { TaskId = waitingFirst, SectionId = later, BeforeTaskId = waitingSecond });
        moved = await GroupAsync(_mona, "Later");
        Assert.Equal([waitingFirst, waitingSecond], Ids(moved.WaitingOnOthers));
        Assert.Equal([second, first], Ids(moved.YourMove));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => MoveAsync(_sara, new MoveMyTaskForm { TaskId = doneLast, IsOnTop = true }));
    }

    [Fact]
    public async Task The_quick_filters_narrow_every_group_to_ones_move_or_to_what_waits_on_others()
    {
        long open = await OwnAsync("Open");
        long waiting = await OwnAsync("Waiting");
        long openLater = await OwnAsync("Open later");
        long waitingLater = await OwnAsync("Waiting later");
        long done = await OwnAsync("Done");
        long later = await AddSectionAsync(_mona, "Later");
        foreach (long task in new[] { openLater, waitingLater })
            await MoveAsync(_mona, new MoveMyTaskForm { TaskId = task, SectionId = later });
        foreach (long task in new[] { waiting, waitingLater })
            await AskSaraAsync(task);

        await SetStatusAsync(done, WorkStatus.Done);

        MyTasks yourMove = await Work(_mona).GetMyTasksAsync(new MyTasksQuery { Where = ReadyFilters.Of(ReadyFilter.WaitingOnMe) }, Ct);
        MyTasks onOthers = await Work(_mona).GetMyTasksAsync(new MyTasksQuery { Where = ReadyFilters.WaitingOnOthers() }, Ct);

        Assert.Equal([[open], [openLater]], yourMove.Groups.Select(group => Ids(group.YourMove)));
        Assert.Empty(yourMove.WaitingOnOthers.Concat(yourMove.CompletedThisWeek));
        Assert.Equal([[waiting], [waitingLater]], onOthers.Groups.Select(group => Ids(group.WaitingOnOthers)));
        Assert.Empty(onOthers.YourMove.Concat(onOthers.CompletedThisWeek));
    }

    private static long[] Ids(IEnumerable<MyTaskRow> rows) => rows.Select(row => row.Task.Id).ToArray();

    private static long[] ListedIds(MyTasks mine) => Ids(mine.YourMove.Concat(mine.WaitingOnOthers).Concat(mine.CompletedThisWeek));

    private void Step() => _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

    private IMyWorkService Work(TestWorkspace.Member member) => _workspace.Server.Api<IMyWorkService>(member.Browser);

    private Task<MyTasks> MineAsync(TestWorkspace.Member member) => Work(member).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private async Task<MyTaskGroup> GroupAsync(TestWorkspace.Member member, string name) => (await MineAsync(member)).Groups.Single(group => group.Name == name);

    private Task<long> AddSectionAsync(TestWorkspace.Member member, string name) => Work(member).AddSectionAsync(new NewMyTaskSectionForm { Name = name }, Ct);

    private Task FoldAsync(TestWorkspace.Member member, FoldMyTasksForm form) => Work(member).SetFoldAsync(form, Ct);

    /// <summary>Moves a task on the member's My Tasks a minute later than what came before.</summary>
    private Task MoveAsync(TestWorkspace.Member member, MoveMyTaskForm form)
    {
        Step();
        return Work(member).MoveAsync(form, Ct);
    }

    /// <summary>Adds a task of Mona's a minute later than what came before.</summary>
    private Task<long> OwnAsync(string name)
    {
        Step();
        return _mona.QuickAddOwnAsync(_project, name);
    }

    /// <summary>Gives the member a seat in a team, as an admin.</summary>
    private Task SeatAsync(TestWorkspace.Member member, (long TeamId, TeamRole Role) seat) =>
        _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = seat.TeamId, PersonId = member.Id, Role = seat.Role }, Ct);

    /// <summary>Runs the end of the time in which the removal of the section with <paramref name="sectionId" /> can be undone.</summary>
    private async Task ExpireAsync(long sectionId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await new MyTaskSectionExpiryHandler(db, _workspace.Server.Clock).HandleAsync(new MyTaskSectionExpiry(sectionId), Ct);
    }

    private Task SetStatusAsync(long taskId, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task AskSaraAsync(long taskId) => _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = taskId, Question = "Which?", DeciderId = _sara.Id }, Ct);

    /// <summary>Takes the Decision request on the task back, a minute later than what came before.</summary>
    private async Task WithdrawAsync(long taskId)
    {
        Step();
        DecisionRequestView request = Assert.Single((await _mona.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!);
        await _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = taskId, DecisionRequestId = request.Id }, Ct);
    }

    /// <summary>Answers the one Decision request on the task that waits, a minute later than what came before.</summary>
    private async Task AnswerAsync(TestWorkspace.Member decider, long taskId)
    {
        Step();
        DecisionRequestView request = (await decider.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!.MaxBy(asked => asked.Id)!;
        await decider.DecisionRequests.DecideAsync(new DecideForm { TaskId = taskId, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Flat" }, Ct);
    }

    /// <summary>Asserts the name of every group of the member's My Tasks and the tasks in it that are their move, in order.</summary>
    private async Task AssertYourMoveAsync(TestWorkspace.Member member, params (string? Name, long[] TaskIds)[] expected) =>
        Assert.Equal(expected, (await MineAsync(member)).Groups.Select(group => (group.Name, Ids(group.YourMove))));

    /// <summary>How an answer reaches someone who was not asked for it at first.</summary>
    public enum Reaching
    {
        RoutedReview,
        RoutedDecision,
        HandedReview,
        AddedReviewer,
        ChangedDecider,
    }
}
