using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class IntakeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _task;

    private ArtAndEngineeringCast _cast = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAsync(postgres));
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Assigning_a_team_puts_the_task_in_its_Intake_with_the_assigner_as_Requester()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        IntakeRow row = Assert.Single(Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks);
        Assert.Equal((_task, "Sketch the hero", "Mona Al-Saud"), (row.Id, row.Name, row.Requester!.Name));
        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Engineering", "Mona Al-Saud", null), (detail.AssigneeTeam!.Name, detail.Requester!.Name, detail.Assignee?.Name));
    }

    [Theory]
    [InlineData("answered")]
    [InlineData("assigned")]
    [InlineData("closed")]
    public async Task A_question_shows_that_the_task_waits_on_its_Requester_until_it_ends(string how)
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        Assert.False((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).IsWaitingOnRequester);

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = _task, Question = "Which size?" }, Ct);

        TaskDetail asked = await _cast.Lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((true, true), (asked.IsWaitingOnRequester, asked.Triage.CanTriage));
        Assert.True(Assert.Single(Assert.Single(await IntakeAsync(_cast.Lina, _cast.EngineeringId)).Tasks).IsWaitingOnRequester);

        switch (how)
        {
            case "answered":
                await _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "A4" }, Ct);
                Assert.False(Assert.Single(Assert.Single(await IntakeAsync(_cast.Lina, _cast.EngineeringId)).Tasks).IsWaitingOnRequester);
                break;
            case "assigned":
                await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);
                break;
            default:
                await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
                break;
        }

        Assert.False((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).IsWaitingOnRequester);
    }

    [Fact]
    public async Task A_projects_row_names_the_team_its_task_is_assigned_to()
    {
        long own = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Frame the page");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        ProjectDetail project = await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Filter = TaskFilter.All }, Ct);

        Dictionary<long, string?> teams = project.Sections.SelectMany(section => section.Tasks).ToDictionary(task => task.Id, task => task.AssigneeTeamName);
        Assert.Equal(("Engineering", null), (teams[_task], teams[own]));
    }

    [Fact]
    public async Task A_projects_row_tells_whether_its_task_waits_in_an_Intake()
    {
        long frame = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Frame the page");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        Assert.Equal([_task], await InIntakeAsync());

        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);
        await _cast.Mona.AssignTeamAsync(frame, _cast.EngineeringId);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = frame, Status = WorkStatus.Done }, Ct);

        Assert.Empty(await InIntakeAsync());

        async Task<IEnumerable<long>> InIntakeAsync() =>
            (await _cast.Omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Filter = TaskFilter.All }, Ct)).Sections.SelectMany(section => section.Tasks).Where(task => task.IsInIntake).Select(task => task.Id);
    }

    [Fact]
    public async Task Once_a_task_is_another_teams_that_teams_rules_say_who_assigns_it()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _cast.Mona.AssignAsync(_task, _cast.Mona.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => _cast.Mona.AssignTeamAsync(_task, _cast.ArtId));
        Assert.False((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).CanAssign);
        Assert.Empty(await _cast.Mona.Tasks.GetAssignableAsync(_task, Ct));
        Assert.Empty(await _cast.Mona.Tasks.GetDestinationsAsync(_task, Ct));
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Omar Salem", "Mona Al-Saud"), (detail.Assignee!.Name, detail.Requester!.Name));
        Assert.Empty(Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks);
    }

    [Fact]
    public async Task A_person_outside_your_teams_is_not_assigned_but_their_team_is_keeping_them_as_Suggested_assignee()
    {
        await _cast.Mona.AssignAsync(_task, _cast.Omar.Id);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Engineering", "Omar Salem", "Mona Al-Saud"),
            (detail.Assignee?.Name, detail.AssigneeTeam!.Name, detail.SuggestedAssignee!.Name, detail.Requester!.Name));
        Assert.Equal("Omar Salem", Assert.Single(Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks).SuggestedAssignee!.Name);
    }

    [Fact]
    public async Task A_person_in_one_of_your_teams_is_assigned_directly()
    {
        await _cast.Workspace.Admin.Teams.SetMemberAsync(new() { TeamId = _cast.EngineeringId, PersonId = _cast.Mona.Id, Role = TeamRole.Member }, Ct);

        await _cast.Mona.AssignAsync(_task, _cast.Omar.Id);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Omar Salem", "Engineering", null), (detail.Assignee!.Name, detail.AssigneeTeam!.Name, detail.SuggestedAssignee?.Name));
    }

    [Fact]
    public async Task A_teammate_in_your_lead_only_team_is_suggested_to_its_Intake_instead()
    {
        await _cast.Workspace.Admin.Teams.SetMemberAsync(new() { TeamId = _cast.EngineeringId, PersonId = _cast.Mona.Id, Role = TeamRole.Member }, Ct);
        await _cast.Workspace.MakeLeadOnlyAsync(_cast.EngineeringId);

        await _cast.Mona.AssignAsync(_task, _cast.Omar.Id);

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Omar Salem"), (detail.Assignee?.Name, detail.SuggestedAssignee!.Name));
    }

    [Fact]
    public async Task Assigning_a_team_needs_a_team_that_exists_and_a_person_who_is_in_some_team()
    {
        TestWorkspace.Member nobody = await _cast.Workspace.AddPersonAsync("Nora Aziz");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => _cast.Mona.AssignTeamAsync(_task, TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => _cast.Mona.AssignAsync(_task, nobody.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task }, Ct));
        Assert.Null((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam);
    }

    [Fact]
    public async Task The_destinations_are_every_team_with_its_people_who_are_not_Guests()
    {
        await _cast.Workspace.AddPersonToAsync("Gus Farouk", (_cast.EngineeringId, TeamRole.Guest));

        IReadOnlyList<TeamChoice> teams = (await _cast.Mona.Tasks.GetDestinationsAsync(_task, Ct))
            .Where(team => team.Id == _cast.ArtId || team.Id == _cast.EngineeringId)
            .ToList();

        Assert.Equal(["Art", "Engineering"], teams.Select(team => team.Name));
        Assert.Equal(["Lina Haddad", "Omar Salem"], teams.Single(team => team.Id == _cast.EngineeringId).People.Select(person => person.Name));
    }

    [Fact]
    public async Task A_landing_task_notifies_only_that_teams_own_lead_and_Dispatchers()
    {
        long platform = await _cast.Workspace.CreateTeamAsync("Platform", _cast.EngineeringId);
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        TestWorkspace.Member dana = await _cast.Workspace.AddPersonToAsync("Dana Omar", (platform, TeamRole.Dispatcher));
        TestWorkspace.Member zaid = await _cast.Workspace.AddPersonToAsync("Zaid Mansour", (platform, TeamRole.Member));

        await _cast.Mona.AssignTeamAsync(_task, platform);

        foreach (TestWorkspace.Member told in new[] { sara, dana })
        {
            InboxItemView item = Assert.Single(await Inbox(told).GetItemsAsync(InboxQueue.TeamIntake, Ct));
            Assert.Equal((NoticeKind.LandedInIntake, _task, true), (item.Kind, item.TaskId, item.IsNew));
            Assert.Equal("⁨Mona Al-Saud⁩ sent ⁨Sketch the hero⁩ to ⁨Platform⁩'s Intake", item.Text);
        }

        foreach (TestWorkspace.Member untold in new[] { _cast.Lina, zaid, _cast.Mona })
            Assert.Empty(await Inbox(untold).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task Assigning_the_same_team_again_notifies_nobody_a_second_time()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Lina.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Omar.AssignTeamAsync(_task, _cast.EngineeringId);

        Assert.Single(await Inbox(_cast.Lina).GetItemsAsync(InboxQueue.TeamIntake, Ct));
    }

    [Fact]
    public async Task Anyone_reads_any_teams_Intake_but_not_the_tasks_they_could_not_otherwise_see()
    {
        TestWorkspace.Member outsider = await _cast.Workspace.AddPersonAsync("Nora Aziz");
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Mona.AssignTeamAsync(hidden, _cast.EngineeringId);

        Assert.Equal([_task], Assert.Single(await IntakeAsync(outsider, _cast.EngineeringId)).Tasks.Select(row => row.Id));
        Assert.Equal([_task], Assert.Single(await IntakeAsync(_cast.Omar, _cast.EngineeringId)).Tasks.Select(row => row.Id));
        Assert.Equal([_task, hidden], Assert.Single(await IntakeAsync(_cast.Lina, _cast.EngineeringId)).Tasks.Select(row => row.Id));
        Assert.Equal([_task, hidden], Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks.Select(row => row.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => IntakeAsync(outsider, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task An_Intake_counts_the_waiting_tasks_its_reader_may_not_see_whatever_the_filter()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        long closed = await _cast.Mona.QuickAddAsync(secret, "Tell everyone");
        foreach (long task in new[] { _task, hidden, closed })
            await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);

        Assert.Equal(1, Assert.Single(await IntakeAsync(_cast.Omar, _cast.EngineeringId)).HiddenCount);
        Assert.Equal(0, Assert.Single(await IntakeAsync(_cast.Lina, _cast.EngineeringId)).HiddenCount);

        IntakeQuery filtered = new() { TeamId = _cast.EngineeringId, Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["nothing"] }] } };
        IntakeGroup none = Assert.Single(await _cast.Workspace.Server.Api<IIntakeService>(_cast.Omar.Browser).GetIntakeAsync(filtered, Ct));
        Assert.Equal((0, 1), (none.Tasks.Count, none.HiddenCount));
    }

    [Fact]
    public async Task An_Intake_tells_who_triages_it_though_its_team_has_nobody_to_assign()
    {
        long empty = await _cast.Workspace.CreateTeamAsync("Video", _cast.EngineeringId);
        await _cast.Mona.AssignTeamAsync(_task, empty);

        IntakeGroup lead = Assert.Single(await IntakeAsync(_cast.Lina, empty));
        IntakeGroup other = Assert.Single(await IntakeAsync(_cast.Mona, empty));

        Assert.Equal((true, 0), (lead.IsTriagedByReader, lead.Members!.Count));
        Assert.False(other.IsTriagedByReader);
    }

    [Fact]
    public async Task A_done_task_leaves_the_Intake()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Empty(Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks);
    }

    [Fact]
    public async Task A_lead_opens_a_Private_projects_task_in_their_Intake_and_assigns_it_without_seeing_the_project()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long task = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        long other = await _cast.Mona.QuickAddAsync(secret, "Tell everyone");
        await _cast.Mona.AssignTeamAsync(task, _cast.EngineeringId);

        TaskDetail opened = await _cast.Lina.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Merge teams", null, true, false, true), (opened.Name, opened.ProjectName, opened.CanEdit, opened.CanAddToProject, opened.CanAssign));
        Assert.Empty(opened.Homes);
        Assert.DoesNotContain(await _cast.Lina.Projects.GetProjectsAsync(Ct), project => project.Id == secret);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Lina.Tasks.GetTaskAsync(other, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _cast.Lina.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _cast.ProjectId }, Ct));

        await _cast.Lina.AcceptAsync(task, _cast.Omar.Id);

        Assert.Equal("Omar Salem", (await _cast.Omar.Tasks.GetTaskAsync(task, Ct)).Assignee!.Name);
    }

    [Fact]
    public async Task The_assignee_and_their_teams_lead_change_the_task_and_its_subtasks_but_not_its_projects()
    {
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (_cast.EngineeringId, TeamRole.Member));
        long sibling = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        long subtask = await _cast.Omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        await _cast.Omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = subtask, Status = WorkStatus.Done }, Ct);
        await _cast.Lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);

        TaskDetail detail = await _cast.Omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((true, WorkStatus.InProgress, WorkStatus.Done), (detail.CanEdit, detail.Status, Assert.Single(detail.Subtasks).Status));
        Assert.False(Assert.Single(detail.Homes).CanEdit);
        Assert.False((await sara.Tasks.GetTaskAsync(_task, Ct)).CanEdit);
        foreach ((TestWorkspace.Member member, long task) in new[] { (sara, _task), (_cast.Omar, sibling) })
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
                () => member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct));
    }

    [Fact]
    public async Task A_closed_task_is_not_returned()
    {
        await _cast.Mona.AssignAsync(_task, _cast.Mona.Id);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.False((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).CanReturn);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskNotReturned, () => _cast.Mona.ReturnAsync(_task, "Too late"));
    }

    [Fact]
    public async Task Whoever_holds_a_task_reads_its_subtasks_but_a_subtask_does_not_open_its_parent()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long parent = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        long subtask = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Tell everyone" }, Ct);
        long sibling = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Move desks" }, Ct);

        await _cast.Mona.AssignTeamAsync(subtask, _cast.EngineeringId);

        Assert.Equal(parent, (await _cast.Lina.Tasks.GetTaskAsync(subtask, Ct)).ParentId);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Lina.Tasks.GetTaskAsync(parent, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _cast.Lina.Tasks.GetTaskAsync(sibling, Ct));

        await _cast.Mona.AssignTeamAsync(parent, _cast.EngineeringId);

        long deeper = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = sibling, Name = "Order boxes" }, Ct);
        Assert.True((await _cast.Lina.Tasks.GetTaskAsync(deeper, Ct)).CanEdit);
        Assert.Equal(["Tell everyone", "Move desks"], (await _cast.Lina.Tasks.GetTaskAsync(parent, Ct)).Subtasks.Select(row => row.Name));
        await _cast.Lina.Tasks.GetTaskAsync(sibling, Ct);
    }

    [Fact]
    public async Task A_Requester_an_assignee_and_a_follower_still_read_a_task_once_its_project_turns_Private()
    {
        TestWorkspace.Member follower = await _cast.Workspace.AddPersonAsync("Nora Aziz");
        TestWorkspace.Member stranger = await _cast.Workspace.AddPersonAsync("Sami Aziz");
        TestWorkspace.Member requester = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        await follower.Followers.FollowTaskAsync(_task, Ct);
        await requester.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        await _cast.Mona.Projects.SetVisibilityAsync(new() { ProjectId = _cast.ProjectId, Visibility = ItemVisibility.Private }, Ct);
        await _cast.Workspace.Admin.Teams.RemoveMemberAsync(_cast.ArtId, requester.Id, Ct);

        foreach (TestWorkspace.Member reader in new[] { requester, _cast.Omar, follower })
            Assert.Equal("Sketch the hero", (await reader.Tasks.GetTaskAsync(_task, Ct)).Name);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => stranger.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task A_Parent_leads_Intake_includes_every_team_below_grouped_by_team()
    {
        long platform = await _cast.Workspace.CreateTeamAsync("Platform", _cast.EngineeringId);
        long web = await _cast.Workspace.CreateTeamAsync("Web", platform);
        long ink = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        long colour = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Colour the hero");
        await _cast.Mona.AssignTeamAsync(_task, web);
        await _cast.Mona.AssignTeamAsync(ink, _cast.EngineeringId);
        await _cast.Mona.AssignTeamAsync(colour, platform);

        IReadOnlyList<IntakeGroup> groups = await IntakeAsync(_cast.Lina, _cast.EngineeringId);

        Assert.Equal(["Engineering", "Platform", "Web"], groups.Select(group => group.TeamName));
        Assert.Equal([ink, colour, _task], groups.Select(group => Assert.Single(group.Tasks).Id));
        Assert.Equal(["Platform", "Web"], (await IntakeAsync(_cast.Lina, platform)).Select(group => group.TeamName));
    }

    [Fact]
    public async Task A_Parent_lead_assigns_in_the_Intake_of_a_team_below()
    {
        long platform = await _cast.Workspace.CreateTeamAsync("Platform", _cast.EngineeringId);
        TestWorkspace.Member sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Member));
        long secret = await _cast.Mona.CreateProjectAsync("Reorganisation", (_cast.ArtId, ItemVisibility.Private));
        long task = await _cast.Mona.QuickAddAsync(secret, "Merge teams");
        await _cast.Mona.AssignTeamAsync(task, platform);

        await _cast.Lina.AcceptAsync(task, sara.Id);

        Assert.Equal("Sara Nasser", (await _cast.Lina.Tasks.GetTaskAsync(task, Ct)).Assignee!.Name);
    }

    [Fact]
    public async Task An_assignee_returns_their_task_to_the_Intake_with_a_note()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);
        Assert.True((await _cast.Omar.Tasks.GetTaskAsync(_task, Ct)).CanReturn);
        Assert.False((await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).CanReturn);

        await _cast.Omar.ReturnAsync(_task, "  I am away next week  ");

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, "Engineering", "Mona Al-Saud"), (detail.Assignee?.Name, detail.AssigneeTeam!.Name, detail.Requester!.Name));
        Assert.Equal(_task, Assert.Single(Assert.Single(await IntakeAsync(_cast.Mona, _cast.EngineeringId)).Tasks).Id);
        ActivityView entry = (await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_task, Ct))[0];
        Assert.Equal((ActivityKind.ReturnedToIntake, "I am away next week", "Omar Salem"), (entry.Kind, entry.To, entry.Actor.Name));
        InboxItemView told = (await Inbox(_cast.Lina).GetItemsAsync(InboxQueue.TeamIntake, Ct))[0];
        Assert.Equal((NoticeKind.ReturnedToIntake, "\u2068Omar Salem\u2069 returned \u2068Sketch the hero\u2069 to \u2068Engineering\u2069's Intake", "I am away next week", true), (told.Kind, told.Text, told.Note, told.IsNew));
    }

    [Fact]
    public async Task A_returned_task_shows_its_note_in_the_Intake_it_waits_in_until_it_is_assigned_again()
    {
        long platform = await _cast.Workspace.CreateTeamAsync("Platform", _cast.EngineeringId);
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        Assert.Equal((null, null), await NotesAsync(_cast.EngineeringId));
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        await _cast.Omar.ReturnAsync(_task, "Needs a brief");
        Assert.Equal(("Needs a brief", "Needs a brief"), await NotesAsync(_cast.EngineeringId));

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).ForwardAsync(new SendToTeamForm { TaskId = _task, TeamId = platform }, Ct);
        Assert.Equal(("Needs a brief", "Needs a brief"), await NotesAsync(platform));

        await _cast.Lina.AcceptAsync(_task, _cast.Lina.Id);
        Assert.Null((await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).ReturnNote);
        await _cast.Lina.AssignTeamAsync(_task, platform);
        Assert.Equal((null, null), await NotesAsync(platform));

        async Task<(string? Row, string? Pane)> NotesAsync(long teamId) =>
            (Assert.Single((await IntakeAsync(_cast.Lina, teamId)).SelectMany(group => group.Tasks)).ReturnNote, (await _cast.Lina.Tasks.GetTaskAsync(_task, Ct)).ReturnNote);
    }

    [Fact]
    public async Task A_task_assigned_inside_a_team_returns_to_that_teams_Intake()
    {
        await _cast.Mona.AssignAsync(_task, _cast.Mona.Id);

        await _cast.Mona.ReturnAsync(_task, "Too busy");

        Assert.Equal(_task, Assert.Single(Assert.Single(await IntakeAsync(_cast.Mona, _cast.ArtId)).Tasks).Id);
    }

    [Fact]
    public async Task Only_the_assignee_returns_a_task_and_only_with_a_note()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotTheAssignee, () => _cast.Omar.ReturnAsync(_task, "No"));
        await _cast.Lina.AcceptAsync(_task, _cast.Omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotTheAssignee, () => _cast.Lina.ReturnAsync(_task, "No"));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingNote, () => _cast.Omar.ReturnAsync(_task, "   "));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoteTooLong, () => _cast.Omar.ReturnAsync(_task, new string('a', ReturnTaskForm.MAX_NOTE_LENGTH + 1)));
        Assert.Equal(_cast.Omar.Id, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task The_history_names_the_team_a_task_was_sent_to()
    {
        await _cast.Mona.AssignTeamAsync(_task, _cast.EngineeringId);

        ActivityView entry = (await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_task, Ct))[0];

        Assert.Equal((ActivityKind.AssignedToTeam, "Engineering"), (entry.Kind, entry.To));
    }

    [Fact]
    public async Task Clearing_the_Suggested_assignee_in_the_same_Intake_logs_no_duplicate_arrival_or_notice()
    {
        await _cast.Mona.AssignAsync(_task, _cast.Omar.Id);
        Assert.Equal(_cast.Omar.Id, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).SuggestedAssignee!.Id);

        await _cast.Lina.AssignTeamAsync(_task, _cast.EngineeringId);
        Assert.Null((await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).SuggestedAssignee);

        IReadOnlyList<ActivityView> activity = await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(_task, Ct);
        Assert.Single(activity, entry => entry.Kind == ActivityKind.AssignedToTeam);
        Assert.Single(await Inbox(_cast.Lina).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.TaskId == _task && item.Kind == NoticeKind.LandedInIntake);
    }

    private IInboxService Inbox(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<IntakeGroup>> IntakeAsync(TestWorkspace.Member reader, long teamId) =>
        _cast.Workspace.Server.Api<IIntakeService>(reader.Browser).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct);
}
