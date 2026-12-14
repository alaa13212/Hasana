using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class HandOffTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _dana = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;
    private long _engineering;
    private long _design;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _design = await _workspace.CreateTeamAsync("Design");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _dana = await _workspace.AddPersonToAsync("Dana Omar", (_design, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_design, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignTeamAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Handing_off_sends_the_task_to_the_other_teams_Intake_and_logs_it()
    {
        await _omar.HandOffAsync(_task, _design);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Design", null, "Mona Al-Saud"), (detail.AssigneeTeam!.Name, detail.Assignee?.Name, detail.Requester!.Name));
        Assert.Equal(["Mona Al-Saud", "Omar Salem"], Chain(detail));
        Assert.Null(detail.BeforeAssignee);
        ActivityView entry = (await ActivityAsync(_task))[0];
        Assert.Equal((ActivityKind.HandedOff, "Engineering", "Design", "Omar Salem"), (entry.Kind, entry.From, entry.To, entry.Actor.Name));
        Assert.Contains(await Inbox(_dana).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == _task && item.Kind == NoticeKind.LandedInIntake);
    }

    [Fact]
    public async Task A_task_never_handed_off_shows_no_chain_and_comes_back_to_its_Requester()
    {
        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Mona Al-Saud"), (detail.RequestChain, detail.BeforeAssignee?.Name));

        long own = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignAsync(own, _mona.Id);
        Assert.Null((await _mona.Tasks.GetTaskAsync(own, Ct)).BeforeAssignee);
    }

    [Fact]
    public async Task The_person_who_handed_off_stays_just_before_whoever_holds_the_task_in_the_team()
    {
        await _workspace.AllowClaimingAsync(_design);
        await _omar.HandOffAsync(_task, _design);

        await Intake(_sara).ClaimAsync(_task, Ct);
        await AssertBeforeAsync("Omar Salem");
        await _sara.ReturnAsync(_task, "Too busy");
        await _dana.AssignAsync(_task, _dana.Id);
        await AssertBeforeAsync("Omar Salem");
        await _dana.AssignAsync(_task, _sara.Id);

        await AssertBeforeAsync("Omar Salem");
        Assert.Equal(["Mona Al-Saud", "Omar Salem", "Sara Nasser"], Chain(await _mona.Tasks.GetTaskAsync(_task, Ct)));
    }

    [Fact]
    public async Task The_Requester_and_everyone_assigned_claiming_or_handing_off_follow_the_task()
    {
        await _workspace.AllowClaimingAsync(_design);
        await _omar.Followers.UnfollowTaskAsync(_task, Ct);

        await _omar.HandOffAsync(_task, _design);
        await Intake(_sara).ClaimAsync(_task, Ct);

        Assert.Equal(["Mona Al-Saud", "Omar Salem", "Sara Nasser"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Followers.Select(person => person.Name));
        await _dana.AssignAsync(_task, _dana.Id);
        await _dana.AssignAsync(_task, _sara.Id);
        Assert.Equal(["Dana Omar", "Mona Al-Saud", "Omar Salem", "Sara Nasser"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Followers.Select(person => person.Name));
    }

    [Fact]
    public async Task A_Forward_keeps_the_chain()
    {
        long sound = await _workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (sound, TeamRole.Lead));
        await _omar.HandOffAsync(_task, _design);

        await Intake(_dana).ForwardAsync(new SendToTeamForm { TaskId = _task, TeamId = sound }, Ct);
        await huda.AssignAsync(_task, huda.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Mona Al-Saud", "Omar Salem", "Huda Karim"], Chain(detail));
        Assert.Equal("Omar Salem", detail.BeforeAssignee!.Name);
    }

    [Fact]
    public async Task Another_team_moving_somebody_elses_task_is_no_hand_off()
    {
        await _lina.AssignTeamAsync(_task, _design);

        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).RequestChain);
        Assert.Equal(ActivityKind.AssignedToTeam, (await ActivityAsync(_task))[0].Kind);
    }

    [Fact]
    public async Task Each_hand_off_joins_the_chain_also_back_to_a_team_already_in_it()
    {
        await _omar.HandOffAsync(_task, _design);
        await _dana.AssignAsync(_task, _sara.Id);

        await _sara.HandOffAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Mona Al-Saud", "Omar Salem", "Sara Nasser", "Omar Salem"], Chain(detail));
        Assert.Equal("Sara Nasser", detail.BeforeAssignee!.Name);
    }

    [Fact]
    public async Task Somebody_assigned_again_after_their_own_hand_off_is_not_just_before_themselves()
    {
        TestWorkspace.Member noor = await _workspace.AddPersonToAsync("Noor Ali", (_engineering, TeamRole.Member));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = noor.Id, Role = TeamRole.Member }, Ct);
        await _lina.AssignAsync(_task, noor.Id);
        await noor.HandOffAsync(_task, _design);

        await _dana.AssignAsync(_task, noor.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Mona Al-Saud", "Noor Ali"], Chain(detail));
        Assert.Equal("Mona Al-Saud", detail.BeforeAssignee!.Name);
    }

    [Fact]
    public async Task The_assignee_sending_the_task_to_another_team_by_assigning_it_hands_it_off_too()
    {
        long other = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(other, _engineering);
        await _lina.AssignAsync(other, _omar.Id);

        await _omar.AssignTeamAsync(_task, _design);
        await _omar.AssignAsync(other, _sara.Id);

        foreach (long task in new[] { _task, other })
        {
            TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
            Assert.Contains("Omar Salem", Chain(detail));
            Assert.Equal(ActivityKind.HandedOff, (await ActivityAsync(task))[0].Kind);
        }

        Assert.Equal("Sara Nasser", (await _mona.Tasks.GetTaskAsync(other, Ct)).SuggestedAssignee!.Name);
    }

    [Fact]
    public async Task Assigning_a_person_of_another_team_directly_hands_the_task_off_to_them()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (platform, TeamRole.Member));

        await _lina.AssignAsync(_task, _lina.Id);
        await _lina.AssignAsync(_task, huda.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(["Mona Al-Saud", "Lina Haddad", "Huda Karim"], Chain(detail));
        Assert.Equal([ActivityKind.Assigned, ActivityKind.HandedOff], (await ActivityAsync(_task)).Take(2).Select(entry => entry.Kind).Order());
    }

    [Fact]
    public async Task A_task_nobody_asked_for_starts_its_chain_with_the_person_who_hands_it_off()
    {
        long own = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignAsync(own, _mona.Id);

        await _mona.HandOffAsync(own, _design);
        await _dana.AssignAsync(own, _sara.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(own, Ct);
        Assert.Equal("Mona Al-Saud", detail.Requester!.Name);
        Assert.Equal(["Mona Al-Saud", "Sara Nasser"], Chain(detail));
    }

    [Fact]
    public async Task Only_the_assignee_hands_off_an_open_task_to_another_team_that_exists()
    {
        foreach (TestWorkspace.Member member in new[] { _mona, _lina, _dana, _workspace.Admin })
            await TestWorkspace.AssertRefusedAsync(Refusal.NotTheAssignee, () => member.HandOffAsync(_task, _design));

        await TestWorkspace.AssertRefusedAsync(Refusal.AlreadyInThatTeam, () => _omar.HandOffAsync(_task, _engineering));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _omar.HandOffAsync(_task, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _omar.Tasks.HandOffAsync(new SendToTeamForm { TaskId = _task }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.HandOffAsync(TestWorkspace.UNKNOWN_ID, _design));

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotHandedOff, () => _omar.HandOffAsync(_task, _design));

        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).RequestChain);
    }

    [Fact]
    public async Task A_closed_task_is_assigned_to_a_person_of_its_team_but_sent_to_no_team()
    {
        TestWorkspace.Member noor = await _workspace.AddPersonToAsync("Noor Hamdan", (_engineering, TeamRole.Member));
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotSentToTeam, () => _omar.AssignTeamAsync(_task, _design));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotSentToTeam, () => _omar.AssignAsync(_task, _sara.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotSentToTeam, () => _omar.AssignTeamAsync(_task, _engineering));
        await _omar.AssignAsync(_task, noor.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((WorkStatus.Done, "Engineering", "Noor Hamdan"), (detail.Status, detail.AssigneeTeam!.Name, detail.Assignee!.Name));
        Assert.Empty(await Inbox(_dana).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task Any_assignee_in_a_lead_only_team_hands_off_but_assigns_nobody()
    {
        await _workspace.MakeLeadOnlyAsync(_engineering);

        Assert.Contains(await _omar.Tasks.GetDestinationsAsync(_task, Ct), team => team.Id == _design);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _omar.AssignTeamAsync(_task, _design));
        await _omar.HandOffAsync(_task, _design);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal("Design", detail.AssigneeTeam!.Name);
        Assert.Equal(["Mona Al-Saud", "Omar Salem"], Chain(detail));
    }

    [Fact]
    public async Task Moving_their_own_task_to_another_team_of_theirs_is_no_hand_off()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);

        await _omar.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, TeamId = _design }, Ct);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Design", "Omar Salem"), (detail.AssigneeTeam!.Name, detail.Assignee!.Name));
        Assert.Null(detail.RequestChain);
        ActivityView entry = Assert.Single(await ActivityAsync(_task), item => item.Kind == ActivityKind.HandedOff);
        Assert.Equal(("Engineering", "Design", "Omar Salem"), (entry.From, entry.To, entry.Actor.Name));
    }

    [Fact]
    public async Task Another_assigner_moving_the_same_assignee_to_another_team_records_AssignedToTeam()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _lina.Id, Role = TeamRole.Lead }, Ct);

        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, TeamId = _design }, Ct);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Design", "Omar Salem"), (detail.AssigneeTeam!.Name, detail.Assignee!.Name));
        Assert.Null(detail.RequestChain);
        ActivityView entry = (await ActivityAsync(_task))[0];
        Assert.Equal((ActivityKind.AssignedToTeam, "Design", "Lina Haddad"), (entry.Kind, entry.To, entry.Actor.Name));
    }

    [Fact]
    public async Task Whoever_handed_off_the_task_of_a_Private_project_follows_and_reads_it_until_they_stop()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Ink the hero");
        await _mona.AssignTeamAsync(task, _engineering);
        await _lina.AssignAsync(task, _omar.Id);

        await _omar.HandOffAsync(task, _design);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(task, Ct);
        Assert.True(detail.IsFollowing);
        Assert.Equal(["Mona Al-Saud", "Omar Salem"], Chain(detail));
        await _omar.Followers.UnfollowTaskAsync(task, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(task, Ct));
    }

    [Fact]
    public async Task Two_hand_offs_at_the_same_time_act_once()
    {
        for (int round = 0; round < 5; round++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Frame {round}");
            await _mona.AssignTeamAsync(task, _engineering);
            await _lina.AssignAsync(task, _omar.Id);

            Refusal?[] outcomes = await Task.WhenAll(OutcomeAsync(_omar.HandOffAsync(task, _design)), OutcomeAsync(_omar.HandOffAsync(task, _art)));

            Assert.Equal([null, Refusal.NotTheAssignee], outcomes.Order());
            Assert.Single(await ActivityAsync(task), entry => entry.Kind == ActivityKind.HandedOff);
            Assert.Equal(["Mona Al-Saud", "Omar Salem"], Chain(await _mona.Tasks.GetTaskAsync(task, Ct)));
        }
    }

    private static IEnumerable<string> Chain(TaskDetail detail) => detail.RequestChain!.Select(person => person.Name);

    private static async Task<Refusal?> OutcomeAsync(Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private async Task AssertBeforeAsync(string name) => Assert.Equal(name, (await _mona.Tasks.GetTaskAsync(_task, Ct)).BeforeAssignee?.Name);

    private IIntakeService Intake(TestWorkspace.Member member) => _workspace.Server.Api<IIntakeService>(member.Browser);

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(taskId, Ct);
}
