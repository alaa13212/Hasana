using Hasana.Domain.Pins;
using Hasana.Application.Pins;
using System.Data.Common;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class VisibilityTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _art;
    private long _characters;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _characters = await _workspace.CreateTeamAsync("Characters", _art);
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_project_is_public_to_the_workspace_unless_it_is_made_private()
    {
        long open = await _mona.CreateProjectAsync("Spring release", _art);
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));

        Assert.Equal([open], await VisibleAmongAsync(_omar, open, secret));
        Assert.Equal([open, secret], await VisibleAmongAsync(_mona, open, secret));
        Assert.Equal(ItemVisibility.Private, (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct)).Visibility);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct));
    }

    [Fact]
    public async Task A_task_and_its_subtasks_in_a_private_project_are_unknown_to_anyone_who_cannot_read_the_project()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Tell everyone" }, Ct);

        Assert.Equal("Merge teams", (await _mona.Tasks.GetTaskAsync(task, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(subtask, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Sneak" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.QuickAddAsync(secret, "Sneak"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.AddSectionAsync(new NewSectionForm { ProjectId = secret, Name = "Sneak" }, Ct));
    }

    [Fact]
    public async Task A_private_project_can_be_shared_with_people_as_it_is_created_and_an_unknown_person_stops_it()
    {
        NewProjectForm form = new() { Name = "Reorganisation", TeamId = _art, Visibility = ItemVisibility.Private, MemberIds = [_omar.Id, _omar.Id] };
        long secret = await _mona.Projects.CreateProjectAsync(form, Ct);
        form.MemberIds = [_omar.Id, TestWorkspace.UNKNOWN_ID];

        Assert.Equal([secret], await VisibleAmongAsync(_omar, secret));
        Assert.Equal([_omar.Id], (await _mona.Projects.GetMembersAsync(secret, Ct)).Select(member => member.PersonId));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.Projects.CreateProjectAsync(form, Ct));
        Assert.Single(await _mona.Projects.GetProjectsAsync(Ct), project => project.TeamId == _art);
    }

    [Fact]
    public async Task A_person_pins_only_projects_they_may_read_and_only_for_themselves()
    {
        long open = await _mona.CreateProjectAsync("Spring release", _art);
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));

        await _omar.Pins.PinAsync(NewPinForm.OfProject(open), Ct);
        await _omar.Pins.PinAsync(NewPinForm.OfProject(open), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Pins.PinAsync(NewPinForm.OfProject(secret), Ct));
        Assert.True((await _omar.Projects.GetProjectsAsync(Ct)).Single(project => project.Id == open).IsPinned);
        Assert.True((await _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = open }, Ct)).IsPinned);
        Assert.DoesNotContain(await _mona.Projects.GetProjectsAsync(Ct), project => project.Id == open && project.IsPinned);
        await _omar.Pins.UnpinAsync(new PinSubject(PinKind.Project, open), Ct);
        Assert.False((await _omar.Projects.GetProjectsAsync(Ct)).Single(project => project.Id == open).IsPinned);
    }

    [Fact]
    public async Task A_private_project_is_read_by_those_who_work_on_its_team_including_leads_above_but_not_guests()
    {
        TestWorkspace.Member rigger = await _workspace.AddPersonToAsync("Zaid Mansour", (_characters, TeamRole.Member));
        long secret = await rigger.CreateProjectAsync("Reorganisation", (_characters, ItemVisibility.Private));
        TestWorkspace.Member artLead = await _workspace.AddPersonToAsync("Saad Al-Qahtani", (_art, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Huda Nasser", (_characters, TeamRole.Dispatcher));
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Layla Farouk", (_characters, TeamRole.Guest));

        foreach (TestWorkspace.Member reader in new[] { artLead, dispatcher })
            Assert.Equal([secret], await VisibleAmongAsync(reader, secret));

        Assert.Empty(await VisibleAmongAsync(guest, secret));
    }

    [Fact]
    public async Task A_private_project_is_read_by_the_leads_and_Dispatchers_of_teams_above_its_owning_team_but_not_their_plain_members()
    {
        TestWorkspace.Member rigger = await _workspace.AddPersonToAsync("Zaid Mansour", (_characters, TeamRole.Member));
        long secret = await rigger.CreateProjectAsync("Reorganisation", (_characters, ItemVisibility.Private));
        long task = await rigger.QuickAddAsync(secret, "Merge teams");
        TestWorkspace.Member artDispatcher = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Dispatcher));

        Assert.Equal([secret], await VisibleAmongAsync(artDispatcher, secret));
        Assert.Equal("Merge teams", (await artDispatcher.Tasks.GetTaskAsync(task, Ct)).Name);
        Assert.Empty(await VisibleAmongAsync(_mona, secret));
    }

    [Fact]
    public async Task A_workspace_admin_reads_every_project_and_task_whatever_its_visibility()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");

        Assert.Equal([secret], await VisibleAmongAsync(_workspace.Admin, secret));
        Assert.Equal("Reorganisation", (await _workspace.Admin.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct)).Name);
        Assert.Equal("Merge teams", (await _workspace.Admin.Tasks.GetTaskAsync(task, Ct)).Name);
    }

    [Fact]
    public async Task A_person_added_to_a_private_project_reads_it_and_its_tasks_until_removed_but_does_not_change_it()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");

        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct);
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct);

        Assert.Equal([_omar.Id], (await _mona.Projects.GetMembersAsync(secret, Ct)).Select(member => member.PersonId));
        Assert.Equal(["Omar Haddad"], (await _omar.Projects.GetMembersAsync(secret, Ct)).Select(member => member.Name));
        Assert.Equal([secret], await VisibleAmongAsync(_omar, secret));
        Assert.Equal("Merge teams", (await _omar.Tasks.GetTaskAsync(task, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.QuickAddAsync(secret, "Sneak"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _omar.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct));

        await _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct);

        Assert.Empty(await VisibleAmongAsync(_omar, secret));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(task, Ct));
        Assert.Empty(await _mona.Projects.GetMembersAsync(secret, Ct));
    }

    [Fact]
    public async Task Whoever_works_on_a_project_changes_its_visibility_and_readers_follow()
    {
        long project = await _mona.CreateProjectAsync("Spring release", _art);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Private }, Ct));

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Private }, Ct);

        Assert.Empty(await VisibleAmongAsync(_omar, project));
        Assert.Equal(ItemVisibility.Private, (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).Visibility);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject,
            () => _omar.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Public }, Ct));

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Public }, Ct);

        Assert.Equal([project], await VisibleAmongAsync(_omar, project));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownVisibility,
            () => _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = (ItemVisibility)99 }, Ct));
    }

    [Fact]
    public async Task Only_those_who_can_read_and_work_on_a_project_manage_its_members_and_only_known_people_are_added()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _omar.Id }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _mona.Id }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetMembersAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret }, Ct));
    }

    [Fact]
    public async Task A_Hasana_link_names_only_the_tasks_and_projects_the_reader_may_read_and_shows_the_rest_as_private()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secretProject, "Merge teams");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member engineer = await _workspace.AddPersonToAsync("Rami Saleh", (engineering, TeamRole.Member));
        long engineeringProject = await engineer.CreateProjectAsync("Platform", engineering);
        long note = await engineer.QuickAddAsync(engineeringProject, "Note");
        string markdown = $"[the task](hasana:task/{secretTask}) [the project](hasana:project/{secretProject})";
        await engineer.DescribeAsync(note, markdown);

        const string expected = "<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"task\"></span> <span class=\"mention mention-private\" data-kind=\"project\"></span></p>\n";
        Assert.Equal(expected, (await engineer.Tasks.GetTaskAsync(note, Ct)).DescriptionHtml);
        long other = await engineer.QuickAddAsync(engineeringProject, "Other note");
        await engineer.DescribeAsync(other, $"[the task](hasana:task/{TestWorkspace.UNKNOWN_ID}) [the project](hasana:project/{TestWorkspace.UNKNOWN_ID})");
        Assert.Equal(expected, (await engineer.Tasks.GetTaskAsync(other, Ct)).DescriptionHtml);
        string html = (await _mona.Tasks.GetTaskAsync(note, Ct)).DescriptionHtml;
        Assert.Contains("#" + secretTask + " Merge teams", html);
        Assert.Contains("Reorganisation", html);
    }

    [Fact]
    public async Task Whether_another_project_lists_a_task_is_asked_of_that_task_alone_not_worked_out_for_the_whole_workspace()
    {
        ReadScope scope = new(_omar.Id, new ReadReach(false, false, [_characters], []));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL enable_indexscan = off; SET LOCAL enable_indexonlyscan = off; SET LOCAL enable_bitmapscan = off", Ct);

        List<string> plan = await ExplainAsync(db.Tasks.Where(scope.Tasks));

        Assert.Contains(plan, line => line.Contains(" on task_homes ", StringComparison.Ordinal));
        Assert.DoesNotContain(WorkedOutForAll(plan), line => line.Contains(" on task_homes ", StringComparison.Ordinal));
    }

    private static async Task<long[]> VisibleAmongAsync(TestWorkspace.Member member, params long[] projectIds)
    {
        HashSet<long> wanted = [.. projectIds];
        return (await member.Projects.GetProjectsAsync(Ct))
            .Select(project => project.Id)
            .Where(wanted.Contains)
            .Order()
            .ToArray();
    }

    private static async Task<List<string>> ExplainAsync(IQueryable<TaskItem> tasks)
    {
        await using DbCommand command = tasks.CreateDbCommand();
        command.CommandText = $"EXPLAIN {command.CommandText}";
        await using DbDataReader reader = await command.ExecuteReaderAsync(Ct);
        List<string> plan = new();
        while (await reader.ReadAsync(Ct))
            plan.Add(reader.GetString(0));

        return plan;
    }

    /// <summary>The lines of <paramref name="plan" /> below the conditions PostgreSQL works out once for every row.</summary>
    private static IEnumerable<string> WorkedOutForAll(IReadOnlyList<string> plan) =>
        plan.Index().Where(line => line.Item.Trim().StartsWith("SubPlan ", StringComparison.Ordinal) && plan.Any(other => other.Contains($"(hashed {line.Item.Trim()})", StringComparison.Ordinal)))
            .SelectMany(line => plan.Skip(line.Index + 1).TakeWhile(below => IndentOf(below) > IndentOf(line.Item)));

    private static int IndentOf(string line) => line.Length - line.TrimStart().Length;
}
