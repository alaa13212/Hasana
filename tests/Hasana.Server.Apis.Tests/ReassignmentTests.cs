using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class ReassignmentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _mona = null!;
    private long _engineering;
    private long _design;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _design = await _workspace.CreateTeamAsync("Design");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_design, TeamRole.Lead));
        _project = await _lina.CreateProjectAsync("Spring release", _engineering);
        _task = await AssignedAsync("Sketch the hero", (_omar.Id, _engineering, _lina));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Removing_a_member_keeps_their_open_tasks_assigned_and_flags_them_for_reassignment()
    {
        long second = await AssignedAsync("Ink the hero", (_omar.Id, _engineering, _lina));
        long closed = await AssignedAsync("Colour the hero", (_omar.Id, _engineering, _lina));
        await StatusAsync(closed, WorkStatus.Done);
        long subtask = await _lina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Shade it" }, Ct);
        await _lina.AssignAsync(subtask, _omar.Id);
        Assert.Empty(await ToReassignAsync(_engineering));

        await RemoveAsync(_lina, _omar.Id);

        TaskDetail detail = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((true, false, _omar.Id), (detail.IsToReassign, detail.IsAssigneeDeactivated, detail.Assignee?.Id));
        Assert.True(Assert.Single(detail.Subtasks).IsToReassign);
        Assert.Equal([(_task, true), (second, true), (closed, false)], await RowsAsync());
        Assert.False((await _lina.Tasks.GetTaskAsync(closed, Ct)).IsToReassign);
        ReassignmentRow[] rows = await ToReassignAsync(_engineering);
        Assert.Equal([_task, second, subtask], rows.Select(row => row.Id));
        Assert.All(rows, row => Assert.Equal("Omar Salem", row.Assignee.Name));
    }

    [Fact]
    public async Task The_teams_lead_is_told_once_per_departure_and_neither_the_leaver_nor_whoever_removed_them_is()
    {
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_engineering, TeamRole.Dispatcher));
        await AssignedAsync("Ink the hero", (_omar.Id, _engineering, _lina));

        await _workspace.Admin.Teams.RemoveMemberAsync(_engineering, _omar.Id, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_engineering, _omar.Id, Ct);

        InboxItemView item = Assert.Single(await DeparturesAsync(_lina));
        Assert.Equal((NoticeKind.LeftTeam, _engineering, "Omar Salem", "⁨Omar Salem⁩ left ⁨Engineering⁩; reassign their open tasks"),
            (item.Kind, item.TeamId, item.Actor.Name, item.Text));
        Assert.Null(item.TaskId);
        Assert.Single(await DeparturesAsync(dana));
        Assert.Empty(await DeparturesAsync(_omar));
        Assert.Empty(await DeparturesAsync(_workspace.Admin));
    }

    [Fact]
    public async Task A_lead_who_removes_a_member_is_not_told_of_their_own_act()
    {
        await RemoveAsync(_lina, _omar.Id);

        Assert.Empty(await DeparturesAsync(_lina));
        Assert.Single(await ToReassignAsync(_engineering));
    }

    [Fact]
    public async Task Nobody_is_told_of_a_departure_that_leaves_no_open_task_behind()
    {
        await StatusAsync(_task, WorkStatus.Done);

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        Assert.Empty(await DeparturesAsync(_lina));
    }

    [Fact]
    public async Task Deactivating_a_person_takes_them_out_of_every_team_and_tells_each_teams_lead_once()
    {
        await SetRoleAsync(_design, (_omar.Id, TeamRole.Member));
        long drawing = await AssignedAsync("Draw the logo", (_omar.Id, _design, _mona));
        IPersonService people = _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser);

        await people.DeactivateAsync(_omar.Id, Ct);
        await people.DeactivateAsync(_omar.Id, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_engineering, _omar.Id, Ct);

        TaskDetail left = await _lina.Tasks.GetTaskAsync(_task, Ct);
        Assert.True(left is { IsToReassign: true, IsAssigneeDeactivated: true });
        Assert.True((await _mona.Tasks.GetTaskAsync(drawing, Ct)).IsToReassign);
        Assert.Equal(_engineering, Assert.Single(await DeparturesAsync(_lina)).TeamId);
        Assert.Equal(_design, Assert.Single(await DeparturesAsync(_mona)).TeamId);
    }

    [Fact]
    public async Task A_mover_keeps_their_tasks_in_the_teams_they_stay_in_and_a_new_role_is_not_leaving()
    {
        await SetRoleAsync(_design, (_omar.Id, TeamRole.Member));
        long drawing = await AssignedAsync("Draw the logo", (_omar.Id, _design, _mona));

        await SetRoleAsync(_engineering, (_omar.Id, TeamRole.Guest));

        Assert.False((await _lina.Tasks.GetTaskAsync(_task, Ct)).IsToReassign);
        Assert.Empty(await DeparturesAsync(_lina));

        await RemoveAsync(_lina, _omar.Id);

        Assert.True((await _lina.Tasks.GetTaskAsync(_task, Ct)).IsToReassign);
        Assert.False((await _mona.Tasks.GetTaskAsync(drawing, Ct)).IsToReassign);
        Assert.Empty(await ToReassignAsync(_design));
        Assert.Empty(await DeparturesAsync(_mona));
    }

    [Fact]
    public async Task The_flag_goes_when_the_task_is_reassigned_sent_to_another_team_closed_or_the_person_is_back()
    {
        long second = await AssignedAsync("Ink the hero", (_omar.Id, _engineering, _lina));
        long third = await AssignedAsync("Colour the hero", (_omar.Id, _engineering, _lina));
        long fourth = await AssignedAsync("Crop the hero", (_omar.Id, _engineering, _lina));
        await RemoveAsync(_lina, _omar.Id);

        await _lina.AssignAsync(_task, _lina.Id);
        await _lina.AssignTeamAsync(second, _design);
        await StatusAsync(third, WorkStatus.Done);

        Assert.Equal([fourth], (await ToReassignAsync(_engineering)).Select(row => row.Id));
        foreach (long task in new[] { _task, second, third })
            Assert.False((await _lina.Tasks.GetTaskAsync(task, Ct)).IsToReassign);

        await StatusAsync(third, WorkStatus.ToDo);
        Assert.True((await _lina.Tasks.GetTaskAsync(third, Ct)).IsToReassign);

        await SetRoleAsync(_engineering, (_omar.Id, TeamRole.Member));
        Assert.Empty(await ToReassignAsync(_engineering));
        Assert.False((await _lina.Tasks.GetTaskAsync(fourth, Ct)).IsToReassign);
    }

    [Fact]
    public async Task The_nearest_lead_above_is_told_while_the_team_has_no_lead_but_the_leaver()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        long mobile = await _workspace.CreateTeamAsync("Mobile", platform);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (mobile, TeamRole.Dispatcher));
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (mobile, TeamRole.Lead));
        await AssignedAsync("Ship the app", (huda.Id, mobile, sara));

        await _workspace.Admin.Teams.RemoveMemberAsync(mobile, huda.Id, Ct);

        Assert.Single(await DeparturesAsync(sara));
        Assert.Single(await DeparturesAsync(dana));
        Assert.Empty(await DeparturesAsync(_lina));
        Assert.Empty(await DeparturesAsync(huda));
    }

    [Fact]
    public async Task A_deactivated_lead_does_not_count_so_the_lead_above_is_told()
    {
        long platform = await _workspace.CreateTeamAsync("Platform", _engineering);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (platform, TeamRole.Lead));
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (platform, TeamRole.Member));
        await AssignedAsync("Ship the app", (huda.Id, platform, sara));
        IPersonService people = _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser);
        await people.DeactivateAsync(sara.Id, Ct);

        await people.DeactivateAsync(huda.Id, Ct);

        Assert.Equal(platform, Assert.Single(await DeparturesAsync(_lina)).TeamId);
    }

    [Fact]
    public async Task Readers_and_their_rights_stay_as_they_were_and_nobody_sees_a_flagged_task_they_cannot_read()
    {
        long secret = await _lina.CreateProjectAsync("Restructure", (_engineering, ItemVisibility.Private));
        long hidden = await _lina.QuickAddAsync(secret, "Plan it");
        await _lina.AssignAsync(hidden, _omar.Id);

        await RemoveAsync(_lina, _omar.Id);

        Assert.True((await _omar.Tasks.GetTaskAsync(hidden, Ct)).IsToReassign);
        Assert.Equal([_task], (await ToReassignAsync(_engineering, _mona)).Select(row => row.Id));
    }

    [Fact]
    public async Task Leaving_and_being_removed_at_once_tells_the_lead_once()
    {
        IPersonService people = _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser);
        TestWorkspace.Member dana = await _workspace.AddPersonToAsync("Dana Omar", (_engineering, TeamRole.Dispatcher));

        ITeamService teams = _workspace.Admin.Teams;

        await Task.WhenAll(people.DeactivateAsync(_omar.Id, Ct), teams.RemoveMemberAsync(_engineering, _omar.Id, Ct), teams.RemoveMemberAsync(_engineering, _omar.Id, Ct));

        Assert.Single(await DeparturesAsync(_lina));
        Assert.Single(await DeparturesAsync(dana));
    }

    [Fact]
    public async Task Assigning_someone_as_they_leave_either_is_refused_or_reaches_the_lead()
    {
        for (int round = 0; round < 8; round++)
        {
            TestWorkspace.Member leaver = await _workspace.AddPersonToAsync($"Leaver {round}", (_engineering, TeamRole.Member));
            long task = await _lina.QuickAddAsync(_project, $"Race {round}");
            Task assigned = _lina.AssignAsync(task, leaver.Id);
            Task removed = _workspace.Admin.Teams.RemoveMemberAsync(_engineering, leaver.Id, Ct);
            await removed;
            bool isRefused = false;
            try
            {
                await assigned;
            }
            catch (RefusedException)
            {
                isRefused = true;
            }

            TaskDetail detail = await _lina.Tasks.GetTaskAsync(task, Ct);
            int told = (await DeparturesAsync(_lina)).Count(item => item.Actor.Id == leaver.Id);
            Assert.Equal((!isRefused, !isRefused, isRefused ? 0 : 1), (detail.Assignee?.Id == leaver.Id, detail.IsToReassign, told));
        }
    }

    /// <summary>A task named <paramref name="name" /> that a lead of <paramref name="seat" />'s team assigned to the person there.</summary>
    private async Task<long> AssignedAsync(string name, (long PersonId, long TeamId, TestWorkspace.Member By) seat)
    {
        (long personId, long teamId, TestWorkspace.Member assigner) = seat;
        long project = teamId == _engineering ? _project : await assigner.CreateProjectAsync(name, teamId);
        long task = await assigner.QuickAddAsync(project, name);
        await assigner.AssignAsync(task, personId);
        return task;
    }

    private Task StatusAsync(long taskId, WorkStatus status) =>
        _lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task RemoveAsync(TestWorkspace.Member by, long personId) => by.Teams.RemoveMemberAsync(_engineering, personId, Ct);

    private Task SetRoleAsync(long teamId, (long PersonId, TeamRole Role) seat) =>
        _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = teamId, PersonId = seat.PersonId, Role = seat.Role }, Ct);

    private async Task<(long, bool)[]> RowsAsync() =>
        (await _lina.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks).Select(row => (row.Id, row.IsToReassign)).ToArray();

    private async Task<ReassignmentRow[]> ToReassignAsync(long teamId, TestWorkspace.Member? reader = null) =>
        (await _workspace.Server.Api<IIntakeService>((reader ?? _lina).Browser).GetIntakeAsync(new IntakeQuery { TeamId = teamId }, Ct))[0].ToReassign.ToArray();

    private async Task<IReadOnlyList<InboxItemView>> DeparturesAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct)).Where(item => item.Kind == NoticeKind.LeftTeam).ToList();
}
