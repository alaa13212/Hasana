using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who is asked when a reviewer or decider can no longer answer, or handed their review on.</summary>
public sealed class ReviewersWhoCannotReviewTests(PostgresContainer postgres) : ReorganisationTestsBase(postgres)
{
    /// <summary>What a lead owes on a task with one stalled review or decision.</summary>
    private static readonly OwedOfKind STALLED = new(OwedKind.StalledAsk, 1, null);

    [Fact]
    public async Task A_teammate_who_took_a_required_review_over_is_asked_again_in_place_of_the_Required_reviewer()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);

        ReviewerView standing = Assert.Single((await DeliverableAsync()).Reviewers, reviewer => reviewer.IsRequired);
        Assert.Equal(("Lina Haddad", "Sara Nasser"), (standing.Person.Name, Assert.Single(standing.StandsInFor).Name));
        await VerdictAsync(Cast.Lina, Verdict.RequestChanges);
        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal(["Huda Karim", "Lina Haddad"], again.Reviewers.Select(reviewer => reviewer.Person.Name));
        Assert.Equal(("Lina Haddad", "Sara Nasser"), (again.Reviewers[1].Person.Name, Assert.Single(again.Reviewers[1].StandsInFor).Name));

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);
        Assert.Equal([Cast.Lina.Id], options.RequiredOn(again.Id, [Cast.Mona.Id]));
        Assert.Equal([Cast.Sara.Id], options.RequiredOn(null, [Cast.Mona.Id]));
        await ChangeAsync(again, Cast.Huda);
        Assert.Equal(["Huda Karim", "Lina Haddad"], (await DeliverableAsync()).Reviewers.Select(reviewer => reviewer.Person.Name));
    }

    [Fact]
    public async Task A_stand_in_who_can_no_longer_review_leaves_the_next_round_to_the_Required_reviewer()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);
        await VerdictAsync(Cast.Huda, Verdict.RequestChanges);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Lina.Id, Ct);

        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal([("Huda Karim", false), ("Sara Nasser", true)], again.Reviewers.Select(reviewer => (reviewer.Person.Name, reviewer.IsRequired)));
    }

    [Fact]
    public async Task A_stand_in_is_not_required_once_the_project_requires_nobody()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);
        await RequireAsync();
        await VerdictAsync(Cast.Huda, Verdict.RequestChanges);

        await ResubmitAsync();

        Assert.All((await DeliverableAsync()).Reviewers, reviewer => Assert.Equal((false, 0), (reviewer.IsRequired, reviewer.StandsInFor.Count)));
    }

    [Fact]
    public async Task Whoever_takes_over_from_a_stand_in_answers_for_everybody_the_stand_in_did_while_the_project_requires_them()
    {
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (Cast.ArtId, TeamRole.Member));
        await RequireAsync(Cast.Sara);
        await RequestAsync(Asked(Cast.Huda));
        await HandAsync(Cast.Sara, Cast.Lina);
        await RequireAsync(Cast.Sara, Cast.Lina);
        await HandAsync(Cast.Lina, nora);

        Assert.Equal(["Lina Haddad", "Sara Nasser"], (await DeliverableAsync()).Reviewers[1].StandsInFor.Select(person => person.Name));
        await VerdictAsync(nora, Verdict.RequestChanges);
        await ResubmitAsync();
        DeliverableView again = await DeliverableAsync();
        Assert.Equal([("Huda Karim", false), ("Nora Aziz", true)], again.Reviewers.Select(reviewer => (reviewer.Person.Name, reviewer.IsRequired)));
        Assert.Equal([nora.Id], (await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).RequiredOn(again.Id, [Cast.Mona.Id]));

        await RequireAsync(nora);
        await VerdictAsync(nora, Verdict.RequestChanges);
        await ResubmitAsync();
        ReviewerView named = (await DeliverableAsync()).Reviewers[1];
        Assert.Equal(("Nora Aziz", true, 0), (named.Person.Name, named.IsRequired, named.StandsInFor.Count));
    }

    [Fact]
    public async Task Whoever_a_next_round_leaves_out_is_named_before_it_is_asked()
    {
        await RequireAsync(Cast.Sara);
        await RequestAsync(new DeliverableForm { ReviewerIds = [Cast.Huda.Id, Cast.Lina.Id], TeamId = Cast.EngineeringId });
        await Cast.EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = (await DeliverableAsync()).Id, TargetId = Cast.Omar.Id }, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Omar.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        Assert.Empty((await DeliverableAsync()).LeftOut);
        await VerdictAsync(Cast.Huda, Verdict.RequestChanges);
        await MakeGuestAsync(Cast.Lina);

        DeliverableView sentBack = await DeliverableAsync();
        Assert.Equal(["Lina Haddad", "Omar Salem"], sentBack.LeftOut.Select(person => person.Name));
        Assert.Equal(["Sara Nasser"], sentBack.UnableRequired.Select(person => person.Name));
        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal(["Huda Karim"], again.Reviewers.Select(reviewer => reviewer.Person.Name));
        Assert.Equal(["Sara Nasser"], again.UnableRequired.Select(person => person.Name));
        Assert.Empty(again.LeftOut);
    }

    [Fact]
    public async Task Another_round_asks_the_unrouted_team_again_and_tells_its_leads()
    {
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { TeamId = Cast.EngineeringId }] }, Ct);
        int told = await Cast.Workspace.ToldAsync(Cast.EngLead, NoticeKind.TeamReviewRequested);
        await Cast.Mona.Reviews.CancelRequestAsync(Cast.TaskId, Ct);

        await ResubmitAsync();

        DeliverableView again = await DeliverableAsync();
        Assert.Equal((2, "Engineering", true), (again.Rounds.Count, again.Team?.Name, again.IsPending));
        Assert.Equal(told + 1, await Cast.Workspace.ToldAsync(Cast.EngLead, NoticeKind.TeamReviewRequested));
        await Cast.EngLead.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = Cast.TaskId, DeliverableId = again.Id, TargetId = Cast.Omar.Id }, Ct);
        await VerdictAsync(Cast.Omar, Verdict.Approve);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_review_that_needs_a_deactivated_person_goes_to_its_Author_until_they_are_back()
    {
        await DueSoonAsync();
        await RequestAsync(Asked(Cast.Sara, Cast.Huda));

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated) == 1);

        TaskDetail stalled = await DetailAsync();
        DeliverableView waiting = stalled.Review!.Deliverables[0];
        Assert.Equal((WorkStatus.InReview, true, null), (stalled.Status, waiting.IsStalled, stalled.Pause));
        await AssertExtendedByHasanaAsync();
        Assert.Equal([("Huda Karim", false), ("Sara Nasser", true)], waiting.Reviewers.Select(reviewer => (reviewer.Person.Name, reviewer.IsDeactivated)));
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        Assert.True((await DeliverableAsync(Cast.Huda)).CanAnswer);
        InboxItemView item = Assert.Single(await InboxOf(Cast.Mona).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.AskedPersonDeactivated);
        Assert.Equal("⁨Sara Nasser⁩ was deactivated; ask somebody else about ⁨Sketch the hero⁩", item.Text);

        await PeopleOf(Cast.Workspace.Admin).ReactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => (await DetailAsync()).Pause is not null);
        DeliverableView back = await DeliverableAsync();
        Assert.Equal((false, 2), (back.IsStalled, back.WaitingOn.Count));
        Assert.All(back.Reviewers, reviewer => Assert.False(reviewer.IsDeactivated));
        Assert.Equal(1, await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated));
    }

    [Fact]
    public async Task A_review_others_can_approve_only_marks_the_deactivated_person()
    {
        DeliverableForm either = Asked(Cast.Sara, Cast.Huda);
        either.Rule = ApprovalRule.AnyOne;
        await RequestAsync(either);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Omar.Id, Ct);

        DeliverableView waiting = await DeliverableAsync();
        Assert.False(waiting.IsStalled);
        Assert.Equal(["Huda Karim"], waiting.WaitingOn.Select(person => person.Name));
        Assert.True(waiting.Reviewers[1].IsDeactivated);
        await VerdictAsync(Cast.Huda, Verdict.Approve);
        Assert.Equal((WorkStatus.Approved, 0), ((await DetailAsync()).Status, await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stall_whose_Author_is_deactivated_is_told_to_the_lead_and_not_to_the_assignee(bool isAuthorAssigned)
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, isAuthorAssigned ? Cast.Mona.Id : Cast.Huda.Id);
        await RequestAsync(Asked(Cast.Sara));
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilToldOfStallAsync(Cast.Lina);

        DeliverableView stalled = await DeliverableAsync(Cast.Huda);
        Assert.Equal((true, true), (stalled.IsStalled, stalled.IsAuthorDeactivated));
        Assert.Equal(["Lina Haddad"], stalled.StallLeads.Select(person => person.Name));
        Assert.Equal((0, 0), (await StallsToldAsync(Cast.Huda), await StallsToldAsync(Cast.Mona)));
    }

    [Fact]
    public async Task A_stall_passes_to_the_lead_once_its_Author_is_deactivated_too()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await RequestAsync(Asked(Cast.Sara));
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = "Which style?", DeciderId = Cast.Sara.Id }, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilToldOfStallAsync(Cast.Mona);
        Assert.Empty((await DeliverableAsync()).StallLeads);
        Assert.Equal(0, await StallsToldAsync(Cast.Lina));

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        await UntilToldOfStallAsync(Cast.Lina);

        TaskDetail detail = await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct);
        Assert.Equal(["Lina Haddad"], detail.Review!.Deliverables[0].StallLeads.Select(person => person.Name));
        Assert.Equal(["Lina Haddad"], Assert.Single(detail.DecisionRequests!).StallLeads.Select(person => person.Name));

        await PeopleOf(Cast.Workspace.Admin).ReactivateAsync(Cast.Mona.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        await RecheckAllAsync();
        Assert.Equal((1, 0), (await StallsToldAsync(Cast.Lina), await StallsToldAsync(Cast.Huda)));
    }

    [Fact]
    public async Task A_stall_in_a_team_without_an_active_lead_goes_to_the_nearest_lead_above_who_can_ask_somebody_else()
    {
        long studio = await Cast.Workspace.CreateTeamAsync("Studio", Cast.EngineeringId);
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Cast.Omar.Id, Role = TeamRole.Member }, Ct);
        await Cast.Lina.AssignTeamAsync(Cast.TaskId, studio);
        await RequestAsync(Asked(Cast.Sara));
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilToldOfStallAsync(Cast.EngLead);

        Assert.Equal((0, 0), (await StallsToldAsync(Cast.Lina), await StallsToldAsync(Cast.Omar)));
        DeliverableView stalled = await DeliverableAsync(Cast.EngLead);
        Assert.Equal(["Tariq Mansour"], stalled.StallLeads.Select(person => person.Name));
        await Cast.EngLead.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { Id = stalled.Id, ReviewerIds = [Cast.Omar.Id] }] }, Ct);
        DeliverableView asked = await DeliverableAsync(Cast.EngLead);
        Assert.Equal((false, 0), (asked.IsStalled, asked.StallLeads.Count));
    }

    [Fact]
    public async Task A_stall_no_lead_was_there_for_is_told_to_the_first_one_named()
    {
        await SetArtRoleAsync(Cast.Lina, TeamRole.Member);
        await StallWithoutAuthorAsync();
        Assert.Empty((await DeliverableAsync(Cast.Huda)).StallLeads);

        await SetArtRoleAsync(Cast.Lina, TeamRole.Lead);
        await UntilToldOfStallAsync(Cast.Lina);

        Assert.Equal(["Lina Haddad"], (await DeliverableAsync(Cast.Huda)).StallLeads.Select(person => person.Name));
    }

    [Fact]
    public async Task A_stall_is_told_to_the_lead_who_takes_over_and_to_nobody_twice()
    {
        await StallWithoutAuthorAsync();
        await UntilToldOfStallAsync(Cast.Lina);

        await SetArtRoleAsync(Cast.Huda, TeamRole.Lead);
        await SetArtRoleAsync(Cast.Lina, TeamRole.Member);
        await UntilToldOfStallAsync(Cast.Huda);

        await SetArtRoleAsync(Cast.Lina, TeamRole.Lead);
        await RecheckAllAsync();
        Assert.Equal((1, 1), (await StallsToldAsync(Cast.Lina), await StallsToldAsync(Cast.Huda)));
    }

    [Fact]
    public async Task A_stall_whose_lead_is_deactivated_is_told_to_the_nearest_lead_above_and_to_nobody_twice()
    {
        await Cast.Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = Cast.ArtId, ParentId = Cast.EngineeringId }, Ct);
        await StallWithoutAuthorAsync();
        await UntilToldOfStallAsync(Cast.Lina);
        Assert.Equal(0, await StallsToldAsync(Cast.EngLead));

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Lina.Id, Ct);
        await UntilToldOfStallAsync(Cast.EngLead);

        await PeopleOf(Cast.Workspace.Admin).ReactivateAsync(Cast.Lina.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Lina.Id, Ct);
        await RecheckAllAsync();
        Assert.Equal(1, await StallsToldAsync(Cast.EngLead));
    }

    [Fact]
    public async Task A_stall_is_told_to_the_lead_above_once_a_team_without_one_moves_under_them()
    {
        await SetArtRoleAsync(Cast.Lina, TeamRole.Member);
        await StallWithoutAuthorAsync();

        await Cast.Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = Cast.ArtId, ParentId = Cast.EngineeringId }, Ct);

        await UntilToldOfStallAsync(Cast.EngLead);
    }

    [Fact]
    public async Task A_stalled_task_given_to_another_team_is_told_to_its_lead_and_to_nobody_twice()
    {
        await StallWithoutAuthorAsync();
        await UntilToldOfStallAsync(Cast.Lina);

        await Cast.Lina.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await UntilToldOfStallAsync(Cast.EngLead);
        Assert.Equal(["Tariq Mansour"], (await DeliverableAsync(Cast.EngLead)).StallLeads.Select(person => person.Name));

        await Cast.EngLead.AssignTeamAsync(Cast.TaskId, Cast.ArtId);
        await RecheckAllAsync();
        await Cast.Lina.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await RecheckAllAsync();
        Assert.Equal((1, 1), (await StallsToldAsync(Cast.Lina), await StallsToldAsync(Cast.EngLead)));
    }

    [Fact]
    public async Task A_stalled_task_a_deleted_project_passes_on_is_told_to_the_lead_of_the_next_project()
    {
        long engines = await Cast.EngLead.CreateProjectAsync("Engines", Cast.EngineeringId);
        await SetArtRoleAsync(Cast.EngLead, TeamRole.Member);
        await Cast.EngLead.Homes.AddHomeAsync(new AddHomeForm { TaskId = Cast.TaskId, ProjectId = engines }, Ct);
        await StallWithoutAuthorAsync();
        await UntilToldOfStallAsync(Cast.Lina);

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Lina.Browser).DeleteProjectAsync(Cast.ProjectId, Ct);

        await UntilToldOfStallAsync(Cast.EngLead);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stall_the_leads_have_the_move_on_is_not_back_to_the_assignee(bool isAuthorGoneFirst)
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await RequestAsync(Asked(Cast.Sara));
        TestWorkspace.Member[] leaving = isAuthorGoneFirst ? [Cast.Mona, Cast.Sara] : [Cast.Sara, Cast.Mona];
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(leaving[0].Id, Ct);
        await RecheckAllAsync();
        Assert.Equal(!isAuthorGoneFirst, await IsBackToHudaAsync());

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(leaving[1].Id, Ct);
        await UntilToldOfStallAsync(Cast.Lina);

        Assert.False(await IsBackToHudaAsync());
    }

    [Fact]
    public async Task A_stall_the_leads_have_the_move_on_is_not_back_to_the_assignee_once_its_blocking_task_completes()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long blocking = await BlockAsync();
        await StallWithoutAuthorAsync();

        await Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocking, Status = WorkStatus.Done }, Ct);

        Assert.False(await IsBackToHudaAsync());
    }

    [Fact]
    public async Task A_stall_is_back_to_an_assignee_who_is_the_lead_with_the_move_once_its_blocking_task_completes()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Lina.Id);
        long blocking = await BlockAsync();
        await StallWithoutAuthorAsync();

        await Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocking, Status = WorkStatus.Done }, Ct);

        MyTaskRow row = Assert.Single((await MineAsync(Cast.Lina)).YourMove, row => row.Task.Id == Cast.TaskId);
        Assert.Equal((true, true, STALLED), (row.IsAssigned, row.IsBack, Assert.Single(row.Owed)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stalled_review_is_the_leads_move_until_somebody_asks_again_or_it_is_cancelled(bool isAskedAgain)
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await StallWithoutAuthorAsync();
        long newer = await Cast.Lina.QuickAddOwnAsync(Cast.ProjectId, "Newer");
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        MyTasks mine = await MineAsync(Cast.Lina);
        Assert.Equal([newer, Cast.TaskId], mine.YourMove.Select(row => row.Task.Id));
        Assert.Equal((false, true, STALLED), (mine.YourMove[1].IsAssigned, mine.YourMove[1].CanChange, Assert.Single(mine.YourMove[1].Owed)));
        Assert.Empty((await MineAsync(Cast.Huda)).YourMove.SelectMany(row => row.Owed));
        Assert.Empty((await MineAsync(Cast.EngLead)).YourMove);
        MyTasks filtered = await MyWorkOf(Cast.Lina).GetMyTasksAsync(new MyTasksQuery { Where = ReadyFilters.Of(ReadyFilter.WaitingOnMe) }, Ct);
        Assert.Equal([newer, Cast.TaskId], filtered.YourMove.Select(row => row.Task.Id));
        TodayAnswer today = Assert.Single((await MyWorkOf(Cast.Lina).GetTodayAsync(Ct)).Answers);
        Assert.Equal((Cast.TaskId, STALLED), (today.OnTask.TaskId, today.OnTask.Owed));

        ChangeSignal told = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Lina.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, Cast.Lina.Id), told.SignalAsync);
        if (isAskedAgain)
        {
            DeliverableForm again = new() { Id = (await DeliverableAsync(Cast.Lina)).Id, ReviewerIds = [Cast.Huda.Id] };
            await Cast.Lina.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [again] }, Ct);
        }
        else
            await Cast.Lina.Reviews.CancelRequestAsync(Cast.TaskId, Ct);

        await told.WaitAsync();
        Assert.Equal([newer], (await MineAsync(Cast.Lina)).YourMove.Select(row => row.Task.Id));
    }

    [Fact]
    public async Task A_stalled_review_and_decision_come_to_the_lead_on_top_and_stay_in_the_section_the_lead_keeps_the_task_in()
    {
        long older = await Cast.Lina.QuickAddOwnAsync(Cast.ProjectId, "Older");
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = "Which style?", DeciderId = Cast.Sara.Id }, Ct);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long newer = await Cast.Lina.QuickAddOwnAsync(Cast.ProjectId, "Newer");
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await StallWithoutAuthorAsync();

        MyTasks mine = await MineAsync(Cast.Lina);
        Assert.Equal([Cast.TaskId, newer, older], mine.YourMove.Select(row => row.Task.Id));
        Assert.Equal(STALLED with { Count = 2 }, Assert.Single(mine.YourMove[0].Owed));

        long later = await MyWorkOf(Cast.Lina).AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);
        await MyWorkOf(Cast.Lina).MoveAsync(new MoveMyTaskForm { TaskId = Cast.TaskId, SectionId = later }, Ct);
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        Assert.Equal([Cast.TaskId], (await MineAsync(Cast.Lina)).Groups.Single(group => group.SectionId == later).YourMove.Select(row => row.Task.Id));

        await Cast.Lina.Reviews.CancelRequestAsync(Cast.TaskId, Ct);
        Assert.Equal(STALLED, Assert.Single((await MineAsync(Cast.Lina)).YourMove.Single(row => row.Task.Id == Cast.TaskId).Owed));
    }

    [Fact]
    public async Task A_task_the_lead_kept_in_a_section_starts_afresh_when_it_comes_back_after_its_stalled_review_was_cancelled()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await StallWithoutAuthorAsync();
        long later = await MyWorkOf(Cast.Lina).AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);
        await MyWorkOf(Cast.Lina).MoveAsync(new MoveMyTaskForm { TaskId = Cast.TaskId, SectionId = later }, Ct);

        await Cast.Lina.Reviews.CancelRequestAsync(Cast.TaskId, Ct);
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Lina.Id);

        MyTasks mine = await MineAsync(Cast.Lina);
        Assert.Contains(Cast.TaskId, mine.YourMove.Select(row => row.Task.Id));
        Assert.Empty(mine.Groups.Single(group => group.SectionId == later).YourMove);
    }

    [Fact]
    public async Task A_stalled_review_is_the_move_of_whoever_leads_the_team_now()
    {
        await StallWithoutAuthorAsync();

        await SetArtRoleAsync(Cast.Huda, TeamRole.Lead);
        await SetArtRoleAsync(Cast.Lina, TeamRole.Member);
        await RecheckAllAsync();

        Assert.Empty((await MineAsync(Cast.Lina)).YourMove);
        Assert.Equal([Cast.TaskId], (await MineAsync(Cast.Huda)).YourMove.Select(row => row.Task.Id));
    }

    [Fact]
    public async Task A_stalled_decision_is_the_leads_move_again_after_an_Undo_and_told_to_nobody_twice()
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        await StallDecisionWithoutAuthorAsync();

        StatusChangeResult completed = await CompleteAsync();
        await RecheckAllAsync();
        Assert.Empty((await MineAsync(Cast.Lina)).YourMove);
        await Cast.Lina.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        await AssertLeftToAsync(Cast.Lina);
        await RecheckAllAsync();
        await AssertLeftToAsync(Cast.Lina);
        long blocking = await BlockAsync();
        await Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocking, Status = WorkStatus.Done }, Ct);
        Assert.False(await IsBackToHudaAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stalled_review_is_the_leads_move_again_once_its_decline_or_merge_is_undone(bool isMerge)
    {
        await Cast.Lina.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await StallWithoutAuthorAsync();
        await AssertLeftToAsync(Cast.EngLead);
        IIntakeService intake = Cast.Workspace.Server.Api<IIntakeService>(Cast.EngLead.Browser);
        long original = await Cast.EngLead.QuickAddAsync(await Cast.EngLead.CreateProjectAsync("Engines", Cast.EngineeringId), "Sketch");

        StatusChangeResult closed = isMerge
            ? await intake.MergeAsync(new MergeDuplicateForm { TaskId = Cast.TaskId, OriginalId = original }, Ct)
            : await intake.DeclineAsync(new DeclineForm { TaskId = Cast.TaskId, Reason = "Not this season" }, Ct);
        await Cast.EngLead.Undo.UndoAsync(closed.UndoToken!.Value, Ct);
        await RecheckAllAsync();

        await AssertLeftToAsync(Cast.EngLead);
    }

    [Fact]
    public async Task A_stall_that_began_while_the_task_was_closed_is_told_to_the_lead_after_the_Undo()
    {
        await AskDecisionAsync();
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        StatusChangeResult completed = await CompleteAsync();
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await RecheckAllAsync();
        Assert.Equal(0, await StallsToldAsync(Cast.Lina));

        await Cast.Lina.Undo.UndoAsync(completed.UndoToken!.Value, Ct);
        await RecheckAllAsync();

        await AssertLeftToAsync(Cast.Lina);
    }

    [Fact]
    public async Task A_stall_that_ended_while_the_task_was_closed_is_nobodys_move_after_the_Undo()
    {
        await StallDecisionWithoutAuthorAsync();
        StatusChangeResult completed = await CompleteAsync();
        await PeopleOf(Cast.Workspace.Admin).ReactivateAsync(Cast.Sara.Id, Ct);
        await RecheckAllAsync();

        await Cast.Lina.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Empty((await MineAsync(Cast.Lina)).YourMove);
        Assert.False(Assert.Single((await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct)).DecisionRequests!).IsStalled);
    }

    [Fact]
    public async Task A_stalled_decision_is_nobodys_move_once_its_task_is_completed_and_opened_again_by_hand()
    {
        await StallDecisionWithoutAuthorAsync();
        await CompleteAsync();

        await Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.InProgress }, Ct);
        await RecheckAllAsync();

        Assert.Empty((await MineAsync(Cast.Lina)).YourMove);
        Assert.False(Assert.Single((await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct)).DecisionRequests!).IsStalled);
        Assert.Equal(1, await StallsToldAsync(Cast.Lina));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stalled_review_is_not_the_move_of_a_lead_who_reviews_it_nor_back_to_the_assignee(bool hasAnswered)
    {
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long blocking = await BlockAsync();
        await RequestAsync(Asked(Cast.Sara, Cast.Lina));
        if (hasAnswered)
            await VerdictAsync(Cast.Lina, Verdict.Approve);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await RecheckAllAsync();

        WorkReviewView review = (await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!;
        Assert.Equal((false, true), (review.CanChange, review.Deliverables[0].IsStallMoveOf(Cast.Lina.Id)));
        OwedKind[] owed = (await MineAsync(Cast.Lina)).YourMove.SelectMany(row => row.Owed).Select(owing => owing.Kind).ToArray();
        Assert.Equal(hasAnswered ? [] : [OwedKind.Review], owed);
        await Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocking, Status = WorkStatus.Done }, Ct);
        Assert.False(await IsBackToHudaAsync());
    }

    [Fact]
    public async Task A_decision_asked_of_a_deactivated_person_goes_to_its_Author()
    {
        await DueSoonAsync();
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = "Which style?", DeciderId = Cast.Sara.Id }, Ct);

        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await UntilAsync(async () => await Cast.Workspace.ToldAsync(Cast.Mona, NoticeKind.AskedPersonDeactivated) == 1);

        TaskDetail detail = await DetailAsync();
        DecisionRequestView stalled = Assert.Single(detail.DecisionRequests!);
        Assert.Equal((WorkStatus.AwaitingDecision, true, null), (detail.Status, stalled.IsStalled, detail.Pause));
        await AssertExtendedByHasanaAsync();
        DecisionRequestForm form = new() { TaskId = Cast.TaskId, DecisionRequestId = stalled.Id, Question = "Which style?", DeciderId = Cast.Sara.Id };
        PeopleRefusedException refused = await Assert.ThrowsAsync<PeopleRefusedException>(() => Cast.Mona.DecisionRequests.ChangeAsync(form, Ct));
        Assert.Equal((Refusal.AskedPersonDeactivated, "Sara Nasser"), (refused.Reason, Assert.Single(refused.Refusal.Names)));

        form.DeciderId = Cast.Huda.Id;
        await Cast.Mona.DecisionRequests.ChangeAsync(form, Ct);
        detail = await DetailAsync();
        Assert.False(Assert.Single(detail.DecisionRequests!).IsStalled);
        Assert.NotNull(detail.Pause);
    }

    [Fact]
    public async Task Naming_a_deactivated_person_or_a_Guest_is_refused_with_their_name()
    {
        await RequestAsync(Asked(Cast.Sara));
        await VerdictAsync(Cast.Sara, Verdict.RequestChanges);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await MakeGuestAsync(Cast.Huda);

        PeopleRefusedException again = await Assert.ThrowsAsync<PeopleRefusedException>(ResubmitAsync);
        Assert.Equal((Refusal.AskedPersonDeactivated, "Sara Nasser"), (again.Reason, Assert.Single(again.Refusal.Names)));
        DeliverableView deliverable = await DeliverableAsync();
        PeopleRefusedException guest = await Assert.ThrowsAsync<PeopleRefusedException>(() => ChangeAsync(deliverable, Cast.Huda));
        Assert.Equal((Refusal.GuestCannotReview, "Huda Karim"), (guest.Reason, Assert.Single(guest.Refusal.Names)));
    }

    [Fact]
    public async Task Required_reviewers_are_picked_among_those_who_may_review_and_stay_marked_once_they_may_not()
    {
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (Cast.ArtId, TeamRole.Guest));
        IReadOnlyList<PersonSummary> candidates = await Cast.Lina.Projects.GetReviewerCandidatesAsync(Cast.ProjectId, Ct);
        Assert.DoesNotContain(candidates, person => person.Id == nora.Id);
        Assert.Contains(candidates, person => person.Id == Cast.Sara.Id);
        Assert.Empty(await Cast.Mona.Projects.GetReviewerCandidatesAsync(Cast.ProjectId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GuestCannotReview, () => RequireAsync(nora));

        await RequireAsync(Cast.Sara);
        await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = Cast.Sara.Id }, Ct);
        await MakeGuestAsync(Cast.Sara);
        ProjectReviewRules rules = await Cast.Lina.Projects.GetReviewRulesAsync(Cast.ProjectId, Ct);
        Assert.Equal(["Sara Nasser"], rules.RequiredReviewers.Select(person => person.Name));
        Assert.Equal([Cast.Sara.Id], rules.UnableReviewerIds);
        await RequireAsync(Cast.Sara, Cast.Huda);

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);
        Assert.Equal(["Sara Nasser"], options.UnableRequired.Select(person => person.Name));
        await RequestAsync(Asked(Cast.Lina));
        WorkReviewView review = (await DetailAsync()).Review!;
        Assert.Equal(["Sara Nasser"], review.UnableRequired.Select(person => person.Name));
        Assert.Equal(["Huda Karim", "Lina Haddad"], review.Deliverables[0].Reviewers.Select(reviewer => reviewer.Person.Name));

        await VerdictAsync(Cast.Lina, Verdict.Approve);
        await VerdictAsync(Cast.Huda, Verdict.Approve);
        WorkReviewView approved = (await DetailAsync()).Review!;
        Assert.Equal(ReviewOutcome.Approved, approved.Outcome);
        Assert.Empty(approved.UnableRequired);
        Assert.Equal(["Sara Nasser"], approved.Deliverables[0].UnableRequired.Select(person => person.Name));
    }

    [Fact]
    public async Task A_cancelled_review_no_longer_names_a_Required_reviewer_who_can_no_longer_review()
    {
        await RequireAsync(Cast.Sara);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await RequestAsync(Asked(Cast.Huda));
        Assert.Equal(["Sara Nasser"], (await DetailAsync()).Review!.UnableRequired.Select(person => person.Name));

        await Cast.Mona.Reviews.CancelRequestAsync(Cast.TaskId, Ct);

        Assert.Empty((await DetailAsync()).Review!.UnableRequired);
    }

    [Fact]
    public async Task Exactly_those_who_cannot_open_the_task_are_told_apart()
    {
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.EngineeringId, PersonId = Cast.Lina.Id, Role = TeamRole.Member }, Ct);
        long studio = await Cast.Workspace.CreateTeamAsync("Studio", Cast.EngineeringId);
        TestWorkspace.Member[] people =
        [
            Cast.Mona, Cast.Sara, Cast.Omar, Cast.EngLead, Cast.Huda,
            await Cast.Workspace.AddPersonToAsync("Aya Below", (Cast.EngineeringId, TeamRole.Member)),
            await Cast.Workspace.AddPersonToAsync("Badr Above", (Cast.EngineeringId, TeamRole.Member)),
            await Cast.Workspace.AddPersonToAsync("Dana Shared", (Cast.EngineeringId, TeamRole.Member)),
            await Cast.Workspace.AddPersonToAsync("Eman Dispatch", (Cast.EngineeringId, TeamRole.Dispatcher)),
        ];
        long parent = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Paint the hero");
        long task = await Cast.Lina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Ink the hero" }, Ct);
        long below = await Cast.Lina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Shade the hero" }, Ct);
        await Cast.Workspace.FollowDirectlyAsync(below, people[5]);
        await Cast.Workspace.FollowDirectlyAsync(parent, people[6]);

        Assert.Equal(["Dana Shared", "Eman Dispatch", "Omar Salem", "Tariq Mansour"], await OutsidersAsync(task, people));
        await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = Cast.ProjectId, PersonId = people[7].Id }, Ct);
        await Cast.Lina.AssignTeamAsync(parent, studio);
        Assert.Equal(["Omar Salem"], await OutsidersAsync(task, people));
    }

    [Fact]
    public async Task Only_people_who_can_read_the_task_are_suggested()
    {
        long task = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        TestWorkspace.Member nora = await Cast.Workspace.AddPersonToAsync("Nora Aziz", (Cast.EngineeringId, TeamRole.Lead));
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.EngineeringId, PersonId = Cast.Lina.Id, Role = TeamRole.Member }, Ct);
        long shared = await Cast.Lina.CreateProjectAsync("Own", (Cast.EngineeringId, ItemVisibility.Private));
        long own = await Cast.Lina.QuickAddAsync(shared, "Paint the hero");

        ReviewRequestOptions ofArt = await Cast.Lina.Reviews.GetRequestOptionsAsync(task, Ct);
        Assert.Contains(nora.Id, ofArt.Candidates.Select(person => person.Id));
        Assert.Contains(nora.Id, ofArt.OutsiderIds);
        Assert.DoesNotContain(Cast.Sara.Id, ofArt.OutsiderIds);
        Assert.DoesNotContain(ofArt.SuggestedId ?? 0, ofArt.OutsiderIds);

        await Cast.Lina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = own, Deliverables = [Asked(Cast.Sara)] }, Ct);
        long next = await Cast.Lina.QuickAddAsync(shared, "Frame the hero");
        ReviewRequestOptions after = await Cast.Lina.Reviews.GetRequestOptionsAsync(next, Ct);
        Assert.Contains(Cast.Sara.Id, after.OutsiderIds);
        Assert.NotEqual(Cast.Sara.Id, after.SuggestedId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_review_says_whether_earlier_approvals_count_in_the_next_round(bool shouldCount)
    {
        await Cast.Lina.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, ShouldCountStaleApprovals = shouldCount }, Ct);
        await RequestAsync(Asked(Cast.Sara));

        Assert.Equal(shouldCount, (await DetailAsync()).Review!.ShouldCountEarlierApprovals);
    }

    /// <summary>The names of those of <paramref name="people" /> marked as not reading the task, having checked that exactly they cannot open it.</summary>
    private async Task<IEnumerable<string>> OutsidersAsync(long task, IReadOnlyList<TestWorkspace.Member> people)
    {
        ReviewRequestOptions options = await Cast.Lina.Reviews.GetRequestOptionsAsync(task, Ct);
        Assert.All(people, person => Assert.Contains(person.Id, options.Candidates.Select(candidate => candidate.Id)));
        foreach (TestWorkspace.Member person in people)
            Assert.Equal(options.OutsiderIds.Contains(person.Id), await TestWorkspace.OutcomeAsync(() => person.Tasks.GetTaskAsync(task, Ct)) == Refusal.UnknownTask);

        return options.Candidates.Where(candidate => options.OutsiderIds.Contains(candidate.Id) && people.Any(person => person.Id == candidate.Id)).Select(person => person.Name);
    }

    private Task DueSoonAsync() => Cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(Cast.TaskId, new DateOnly(2026, 12, 20)), Ct);

    /// <summary>Checks that the Due date moved out as the review stopped waiting, recorded as made by Hasana.</summary>
    private async Task AssertExtendedByHasanaAsync()
    {
        ActivityView moved = Assert.Single((await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Mona.Browser).GetLatestActivityAsync(Cast.TaskId, Ct)).Each(), entry => entry.Kind == ActivityKind.DueDateExtended);
        Assert.Equal(ActorKind.Hasana, moved.Actor.Kind);
    }

    private static DeliverableForm Asked(params TestWorkspace.Member[] reviewers) => new() { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() };

    /// <summary>Runs the queued rechecks of open reviews until <paramref name="isDone" /> holds.</summary>
    private async Task UntilAsync(Func<Task<bool>> isDone)
    {
        using DueJobs jobs = new(Cast.Workspace.Server, JobRunner<RecheckReviews>.Type);
        await jobs.RunUntilAsync(isDone, "The recheck did not run.");
    }

    /// <summary>Runs every queued recheck of open reviews.</summary>
    private async Task RecheckAllAsync()
    {
        using DueJobs jobs = new(Cast.Workspace.Server, JobRunner<RecheckReviews>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }

    /// <summary>Has Mona ask Sara for a review and deactivates both.</summary>
    private async Task StallWithoutAuthorAsync()
    {
        await RequestAsync(Asked(Cast.Sara));
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await RecheckAllAsync();
    }

    /// <summary>Has Mona ask Sara for a decision the task can be completed without and deactivates both.</summary>
    private async Task StallDecisionWithoutAuthorAsync()
    {
        await AskDecisionAsync();
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Mona.Id, Ct);
        await PeopleOf(Cast.Workspace.Admin).DeactivateAsync(Cast.Sara.Id, Ct);
        await RecheckAllAsync();
        await AssertLeftToAsync(Cast.Lina);
    }

    private Task AskDecisionAsync() =>
        Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = Cast.TaskId, Question = "Which style?", DeciderId = Cast.Sara.Id, IsRequired = false }, Ct);

    private Task<StatusChangeResult> CompleteAsync() => Cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Cast.TaskId, Status = WorkStatus.Done }, Ct);

    /// <summary>Checks that the one stall of the task is the move of <paramref name="lead" />, who was told of it once.</summary>
    private async Task AssertLeftToAsync(TestWorkspace.Member lead)
    {
        MyTaskRow row = Assert.Single((await MineAsync(lead)).YourMove, row => row.Task.Id == Cast.TaskId);
        Assert.Equal((STALLED, 1), (Assert.Single(row.Owed), await StallsToldAsync(lead)));
    }

    /// <summary>Whether Huda's My Tasks marks the task as back to her.</summary>
    private async Task<bool> IsBackToHudaAsync()
    {
        MyTasks mine = await MineAsync(Cast.Huda);
        return mine.YourMove.Concat(mine.WaitingOnOthers).Single(row => row.Task.Id == Cast.TaskId).IsBack;
    }

    /// <summary>Makes the task wait on a new one, and answers the id of that.</summary>
    private async Task<long> BlockAsync()
    {
        long blocking = await Cast.Lina.QuickAddAsync(Cast.ProjectId, "Ink the hero");
        await Cast.Workspace.Server.Api<IDependencyService>(Cast.Lina.Browser).SetDependencyAsync(new DependencyForm { TaskId = Cast.TaskId, OtherTaskId = blocking }, Ct);
        return blocking;
    }

    private Task<MyTasks> MineAsync(TestWorkspace.Member person) => MyWorkOf(person).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private IMyWorkService MyWorkOf(TestWorkspace.Member person) => Cast.Workspace.Server.Api<IMyWorkService>(person.Browser);

    private Task<int> StallsToldAsync(TestWorkspace.Member person) => Cast.Workspace.ToldAsync(person, NoticeKind.AskedPersonDeactivated);

    /// <summary>Runs the queued rechecks until <paramref name="person" /> was told once of a stall.</summary>
    private Task UntilToldOfStallAsync(TestWorkspace.Member person) => UntilAsync(async () => await StallsToldAsync(person) == 1);

    private IPersonService PeopleOf(TestWorkspace.Member admin) => Cast.Workspace.Server.Api<IPersonService>(admin.Browser);

    private IInboxService InboxOf(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IInboxService>(member.Browser);

    private Task RequireAsync(params TestWorkspace.Member[] reviewers) => Cast.Lina.Projects.SetReviewRulesAsync(
        new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = true, RequiredReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }, Ct);

    private Task MakeGuestAsync(TestWorkspace.Member person) => SetArtRoleAsync(person, TeamRole.Guest);

    private Task SetArtRoleAsync(TestWorkspace.Member person, TeamRole role) =>
        Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = person.Id, Role = role }, Ct);

    private Task RequestAsync(DeliverableForm asked) => Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [asked] }, Ct);

    private Task ChangeAsync(DeliverableView deliverable, TestWorkspace.Member reviewer) =>
        Cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { Id = deliverable.Id, ReviewerIds = [reviewer.Id] }] }, Ct);

    private async Task HandAsync(TestWorkspace.Member from, TestWorkspace.Member to) =>
        await from.Reviews.HandAsync(new HandReviewForm { TaskId = Cast.TaskId, DeliverableId = (await DeliverableAsync()).Id, TargetId = to.Id }, Ct);

    private async Task ResubmitAsync() => await Cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = (await DeliverableAsync()).Id }, Ct);

    private async Task VerdictAsync(TestWorkspace.Member reviewer, Verdict verdict)
    {
        DeliverableView deliverable = await DeliverableAsync();
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, Comment = "Noted." }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct);

    private async Task<DeliverableView> DeliverableAsync(TestWorkspace.Member? reader = null) => Assert.Single((await (reader ?? Cast.Mona).Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables);
}
