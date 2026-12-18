using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class IntakeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Assigning_a_team_puts_the_task_in_its_Intake_with_the_assigner_as_Requester()
    {
        await _mona.AssignTeamAsync(_task, _engineering);

        IntakeRow row = Assert.Single(Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks);
        Assert.Equal((_task, "Sketch the hero", "Mona Al-Saud"), (row.Id, row.Name, row.Requester!.Name));
        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Engineering", "Mona Al-Saud", null), (detail.AssigneeTeam!.Name, detail.Requester!.Name, detail.Assignee?.Name));
    }

    [Fact]
    public async Task Once_a_task_is_another_teams_that_teams_rules_say_who_assigns_it()
    {
        await _mona.AssignTeamAsync(_task, _engineering);

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _mona.AssignAsync(_task, _mona.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _mona.AssignTeamAsync(_task, _art));
        Assert.False((await _mona.Tasks.GetTaskAsync(_task, Ct)).CanAssign);
        Assert.Empty(await _mona.Tasks.GetAssignableAsync(_task, Ct));
        Assert.Empty(await _mona.Tasks.GetDestinationsAsync(_task, Ct));
        await _lina.AssignAsync(_task, _omar.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Omar Salem", "Mona Al-Saud"), (detail.Assignee!.Name, detail.Requester!.Name));
        Assert.Empty(Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks);
    }

    [Fact]
    public async Task A_person_outside_your_teams_is_not_assigned_but_their_team_is_keeping_them_as_Suggested_assignee()
    {
        await _mona.AssignAsync(_task, _omar.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Engineering", "Omar Salem", "Mona Al-Saud"),
            (detail.Assignee?.Name, detail.AssigneeTeam!.Name, detail.SuggestedAssignee!.Name, detail.Requester!.Name));
        Assert.Equal("Omar Salem", Assert.Single(Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks).SuggestedAssignee!.Name);
    }

    [Fact]
    public async Task A_person_in_one_of_your_teams_is_assigned_directly()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new() { TeamId = _engineering, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);

        await _mona.AssignAsync(_task, _omar.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Omar Salem", "Engineering", null), (detail.Assignee!.Name, detail.AssigneeTeam!.Name, detail.SuggestedAssignee?.Name));
    }

    [Fact]
    public async Task A_teammate_in_your_lead_only_team_is_suggested_to_its_Intake_instead()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new() { TeamId = _engineering, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        await _workspace.MakeLeadOnlyAsync(_engineering);

        await _mona.AssignAsync(_task, _omar.Id);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Omar Salem"), (detail.Assignee?.Name, detail.SuggestedAssignee!.Name));
    }

    [Fact]
    public async Task Assigning_a_team_needs_a_team_that_exists_and_a_person_who_is_in_some_team()
    {
        TestWorkspace.Member nobody = await _workspace.AddPersonAsync("Nora Aziz");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _mona.AssignTeamAsync(_task, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => _mona.AssignAsync(_task, nobody.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task }, Ct));
        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam);
    }

    [Fact]
    public async Task The_destinations_are_every_team_with_its_people_who_are_not_Guests()
    {
        await _workspace.AddPersonToAsync("Gus Farouk", (_engineering, TeamRole.Guest));

        IReadOnlyList<TeamChoice> teams = (await _mona.Tasks.GetDestinationsAsync(_task, Ct))
            .Where(team => team.Id == _art || team.Id == _engineering)
            .ToList();

        Assert.Equal(["Art", "Engineering"], teams.Select(team => team.Name));
        Assert.Equal(["Lina Haddad", "Omar Salem"], teams.Single(team => team.Id == _engineering).People.Select(person => person.Name));
    }

    [Fact]
    public async Task A_landing_task_notifies_only_that_teams_own_lead_and_Dispatchers()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (platform, TeamRole.Dispatcher));
        TestWorkspace.Member zaid = await _workspace.AddPersonToAsync("Zaid Mansour", (platform, TeamRole.Member));

        await _mona.AssignTeamAsync(_task, platform);

        foreach (TestWorkspace.Member told in new[] { sara, dana })
        {
            InboxItemView item = Assert.Single(await Inbox(told).GetItemsAsync(InboxQueue.TeamIntake, Ct));
            Assert.Equal((NoticeKind.LandedInIntake, _task, true), (item.Kind, item.TaskId, item.IsNew));
            Assert.Equal("⁨Mona Al-Saud⁩ sent ⁨Sketch the hero⁩ to ⁨Platform⁩'s Intake", item.Text);
        }

        foreach (TestWorkspace.Member untold in new[] { _lina, zaid, _mona })
            Assert.Empty(await Inbox(untold).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task Assigning_the_same_team_again_notifies_nobody_a_second_time()
    {
        await _mona.AssignTeamAsync(_task, _engineering);
        await _lina.AssignTeamAsync(_task, _engineering);
        await _omar.AssignTeamAsync(_task, _engineering);

        Assert.Single(await Inbox(_lina).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task Anyone_reads_any_teams_Intake_but_not_the_tasks_they_could_not_otherwise_see()
    {
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Nora Aziz");
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignTeamAsync(_task, _engineering);
        await _mona.AssignTeamAsync(hidden, _engineering);

        Assert.Equal([_task], Assert.Single(await IntakeAsync(outsider, _engineering)).Tasks.Select(row => row.Id));
        Assert.Equal([_task], Assert.Single(await IntakeAsync(_omar, _engineering)).Tasks.Select(row => row.Id));
        Assert.Equal([_task, hidden], Assert.Single(await IntakeAsync(_lina, _engineering)).Tasks.Select(row => row.Id));
        Assert.Equal([_task, hidden], Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks.Select(row => row.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => IntakeAsync(outsider, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task A_done_task_leaves_the_Intake()
    {
        await _mona.AssignTeamAsync(_task, _engineering);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Empty(Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks);
    }

    [Fact]
    public async Task A_lead_opens_a_Private_projects_task_in_their_Intake_and_assigns_it_without_seeing_the_project()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");
        long other = await _mona.QuickAddAsync(secret, "Tell everyone");
        await _mona.AssignTeamAsync(task, _engineering);

        TaskDetail opened = await _lina.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Merge teams", null, true, false, true), (opened.Name, opened.ProjectName, opened.CanEdit, opened.CanAddToProject, opened.CanAssign));
        Assert.Empty(opened.Homes);
        Assert.DoesNotContain(await _lina.Projects.GetProjectsAsync(Ct), project => project.Id == secret);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _lina.Tasks.GetTaskAsync(other, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _lina.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _project }, Ct));

        await _lina.AssignAsync(task, _omar.Id);

        Assert.Equal("Omar Salem", (await _omar.Tasks.GetTaskAsync(task, Ct)).Assignee!.Name);
    }

    [Fact]
    public async Task The_assignee_and_their_teams_lead_change_the_task_and_its_subtasks_but_not_its_projects()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_engineering, TeamRole.Member));
        long sibling = await _mona.QuickAddAsync(_project, "Ink the hero");
        await _mona.AssignTeamAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);

        long subtask = await _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = subtask, Status = WorkStatus.Done }, Ct);
        await _lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((true, WorkStatus.InProgress, WorkStatus.Done), (detail.CanEdit, detail.Status, Assert.Single(detail.Subtasks).Status));
        Assert.False(Assert.Single(detail.Homes).CanEdit);
        Assert.False((await sara.Tasks.GetTaskAsync(_task, Ct)).CanEdit);
        foreach ((TestWorkspace.Member member, long task) in new[] { (sara, _task), (_omar, sibling) })
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
                () => member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct));
    }

    [Fact]
    public async Task A_closed_task_is_not_returned()
    {
        await _mona.AssignAsync(_task, _mona.Id);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.False((await _mona.Tasks.GetTaskAsync(_task, Ct)).CanReturn);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReturned, () => _mona.ReturnAsync(_task, "Too late"));
    }

    [Fact]
    public async Task Whoever_holds_a_task_reads_its_subtasks_but_a_subtask_does_not_open_its_parent()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long parent = await _mona.QuickAddAsync(secret, "Merge teams");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Tell everyone" }, Ct);
        long sibling = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Move desks" }, Ct);

        await _mona.AssignTeamAsync(subtask, _engineering);

        Assert.Equal(parent, (await _lina.Tasks.GetTaskAsync(subtask, Ct)).ParentId);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _lina.Tasks.GetTaskAsync(parent, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _lina.Tasks.GetTaskAsync(sibling, Ct));

        await _mona.AssignTeamAsync(parent, _engineering);

        long deeper = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = sibling, Name = "Order boxes" }, Ct);
        Assert.True((await _lina.Tasks.GetTaskAsync(deeper, Ct)).CanEdit);
        Assert.Equal(["Tell everyone", "Move desks"], (await _lina.Tasks.GetTaskAsync(parent, Ct)).Subtasks.Select(row => row.Name));
        await _lina.Tasks.GetTaskAsync(sibling, Ct);
    }

    [Fact]
    public async Task A_Requester_an_assignee_and_a_follower_still_read_a_task_once_its_project_turns_Private()
    {
        TestWorkspace.Member follower = await _workspace.AddPersonAsync("Nora Aziz");
        TestWorkspace.Member stranger = await _workspace.AddPersonAsync("Sami Aziz");
        TestWorkspace.Member requester = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        await follower.Followers.FollowTaskAsync(_task, Ct);
        await requester.AssignTeamAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);

        await _mona.Projects.SetVisibilityAsync(new() { ProjectId = _project, Visibility = ProjectVisibility.Private }, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, requester.Id, Ct);

        foreach (TestWorkspace.Member reader in new[] { requester, _omar, follower })
            Assert.Equal("Sketch the hero", (await reader.Tasks.GetTaskAsync(_task, Ct)).Name);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => stranger.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task A_Parent_leads_Intake_includes_every_team_below_grouped_by_team()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        long web = await _workspace.CreateTeamAsync("Web", platform);
        long ink = await _mona.QuickAddAsync(_project, "Ink the hero");
        long colour = await _mona.QuickAddAsync(_project, "Colour the hero");
        await _mona.AssignTeamAsync(_task, web);
        await _mona.AssignTeamAsync(ink, _engineering);
        await _mona.AssignTeamAsync(colour, platform);

        IReadOnlyList<IntakeGroup> groups = await IntakeAsync(_lina, _engineering);

        Assert.Equal(["Engineering", "Platform", "Web"], groups.Select(group => group.TeamName));
        Assert.Equal([ink, colour, _task], groups.Select(group => Assert.Single(group.Tasks).Id));
        Assert.Equal(["Platform", "Web"], (await IntakeAsync(_lina, platform)).Select(group => group.TeamName));
    }

    [Fact]
    public async Task A_Parent_lead_assigns_in_the_Intake_of_a_team_below()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Member));
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignTeamAsync(task, platform);

        await _lina.AssignAsync(task, sara.Id);

        Assert.Equal("Sara Nasser", (await _lina.Tasks.GetTaskAsync(task, Ct)).Assignee!.Name);
    }

    [Fact]
    public async Task An_assignee_returns_their_task_to_the_Intake_with_a_note()
    {
        await _mona.AssignTeamAsync(_task, _engineering);
        await _lina.AssignAsync(_task, _omar.Id);
        Assert.True((await _omar.Tasks.GetTaskAsync(_task, Ct)).CanReturn);
        Assert.False((await _lina.Tasks.GetTaskAsync(_task, Ct)).CanReturn);

        await _omar.ReturnAsync(_task, "  I am away next week  ");

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Engineering", "Mona Al-Saud"), (detail.Assignee?.Name, detail.AssigneeTeam!.Name, detail.Requester!.Name));
        Assert.Equal(_task, Assert.Single(Assert.Single(await IntakeAsync(_mona, _engineering)).Tasks).Id);
        ActivityView entry = (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct))[0];
        Assert.Equal((ActivityKind.ReturnedToIntake, "I am away next week", "Omar Salem"), (entry.Kind, entry.To, entry.Actor.Name));
        Assert.Equal(2, (await Inbox(_lina).GetItemsAsync(InboxQueue.TeamIntake, Ct)).Count);
    }

    [Fact]
    public async Task A_task_assigned_inside_a_team_returns_to_that_teams_Intake()
    {
        await _mona.AssignAsync(_task, _mona.Id);

        await _mona.ReturnAsync(_task, "Too busy");

        Assert.Equal(_task, Assert.Single(Assert.Single(await IntakeAsync(_mona, _art)).Tasks).Id);
    }

    [Fact]
    public async Task Only_the_assignee_returns_a_task_and_only_with_a_note()
    {
        await _mona.AssignTeamAsync(_task, _engineering);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotTheAssignee, () => _omar.ReturnAsync(_task, "No"));
        await _lina.AssignAsync(_task, _omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotTheAssignee, () => _lina.ReturnAsync(_task, "No"));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingNote, () => _omar.ReturnAsync(_task, "   "));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoteTooLong, () => _omar.ReturnAsync(_task, new string('a', ReturnTaskForm.MAX_NOTE_LENGTH + 1)));
        Assert.Equal(_omar.Id, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task The_history_names_the_team_a_task_was_sent_to()
    {
        await _mona.AssignTeamAsync(_task, _engineering);

        ActivityView entry = (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct))[0];

        Assert.Equal((ActivityKind.AssignedToTeam, "Engineering"), (entry.Kind, entry.To));
    }

    [Fact]
    public async Task Clearing_the_Suggested_assignee_in_the_same_Intake_logs_no_duplicate_arrival_or_notice()
    {
        await _mona.AssignAsync(_task, _omar.Id);
        Assert.Equal(_omar.Id, (await _mona.Tasks.GetTaskAsync(_task, Ct)).SuggestedAssignee!.Id);

        await _lina.AssignTeamAsync(_task, _engineering);
        Assert.Null((await _mona.Tasks.GetTaskAsync(_task, Ct)).SuggestedAssignee);

        IReadOnlyList<ActivityView> activity = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);
        Assert.Single(activity, entry => entry.Kind == ActivityKind.AssignedToTeam);
        Assert.Single(await Inbox(_lina).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == _task && item.Kind == NoticeKind.LandedInIntake);
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<IntakeGroup>> IntakeAsync(TestWorkspace.Member reader, long teamId) =>
        _workspace.Server.Api<IIntakeService>(reader.Browser).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct);
}
