using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Agents;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads Task templates and makes tasks from them with, driven through the MCP endpoint on a Wednesday.</summary>
public sealed class AgentTaskTemplateToolTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private static readonly DateOnly SUNDAY = new(2026, 12, 20);

    private AirTeam _air = null!;

    [Fact]
    public async Task A_read_only_agent_lists_and_reads_the_Task_templates_of_projects_its_person_may_read()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Description = $"Ask [](hasana:person/{Sami.Id})", StartAfter = 0, DueAfter = 2, Assignee = TemplateAssignee.USER },
            new TemplateTaskForm { Depth = 1, Name = "Write", Description = "Short", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId), DueAfter = 1, Repeat = new RepeatPatternForm { Kind = RepeatKind.WorkingDays } });
        await using McpClient reader = await OpenAsync(Cast.Omar, AgentAccess.ReadOnly);

        AgentPage<TaskTemplateSummary> listed = await reader.ReadAsync<AgentPage<TaskTemplateSummary>>("list_task_templates", new { projectId = Cast.ProjectId });
        AgentTaskTemplate read = await reader.ReadAsync<AgentTaskTemplate>("get_task_template", new { templateId = id });

        Assert.Equal([new TaskTemplateSummary(id, "Launch", "Launch", 1)], listed.Items);
        Assert.Equal((new AgentNamed(Cast.ProjectId, "Spring release"), null), (read.Project, read.ProjectTemplate));
        AgentTemplateTask task = read.Tasks[0];
        Assert.Equal(("Launch", 0, $"Ask [@Sami Nasser](hasana:person/{Sami.Id})", 0, 2, TemplateAssigneeKind.User, null),
            (task.Name, task.Depth, task.Description, task.StartAfter, task.DueAfter, task.AssigneeKind, task.AssigneeName));
        AgentTemplateTask write = read.Tasks[1];
        Assert.Equal(("Write", 1, "Short", "Sami Nasser", "Art", RepeatKind.WorkingDays), (write.Name, write.Depth, write.Description, write.AssigneeName, write.TeamName, write.Repeat?.Kind));

        await Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = Cast.ProjectId, Visibility = ItemVisibility.Private }, Ct);
        await reader.AssertRefusedAsync(Refusal.UnknownProject, ("list_task_templates", McpClientCalls.Args(new { projectId = Cast.ProjectId })));
        await reader.AssertRefusedAsync(Refusal.UnknownTaskTemplate, ("get_task_template", McpClientCalls.Args(new { templateId = id })));
        await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, Creating(new { projectId = Cast.ProjectId, name = "Autumn launch", templateId = id }));
    }

    [Fact]
    public async Task A_read_only_agent_reads_what_is_expected_on_the_task_and_its_subtasks()
    {
        await Sami.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = "Figma file", LinkHost = "figma.com" }, Ct);
        long figma = (await Sami.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Figma file").Id;
        long link = await Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm
            {
                Name = "Launch",
                Expected =
                [
                    new TemplateExpectedForm { KindId = figma, Name = "Hero", Note = "Three sizes", Approver = ExpectedApprover.Person(Sami.Id) },
                    new TemplateExpectedForm { KindId = link, Approver = ExpectedApprover.Team(Cast.StudioId) },
                    new TemplateExpectedForm { Name = "Sign-off", Approver = ExpectedApprover.ASKER },
                ],
            },
            new TemplateTaskForm { Depth = 1, Name = "Write", Expected = [new TemplateExpectedForm { Name = "Draft" }] },
            new TemplateTaskForm { Depth = 1, Name = "Send" });

        IReadOnlyList<AgentTemplateTask> tasks = await ReadTasksAsync(id);

        IReadOnlyList<AgentTemplateExpected> expected = tasks[0].Expected;
        Assert.All(expected, item => Assert.NotEqual(0, item.Id));
        Assert.Equal(
            [
                new AgentTemplateExpected(expected[0].Id, "Hero", "Figma file", DeliverableCarries.Link, "Three sizes")
                {
                    KindId = figma, LinkHost = "figma.com", Approver = new AgentExpectedApprover(ExpectedApproverKind.Person, Sami.Id, "Sami Nasser"),
                },
                new AgentTemplateExpected(expected[1].Id, "Link", "Link", DeliverableCarries.Link, null)
                {
                    KindId = link, Approver = new AgentExpectedApprover(ExpectedApproverKind.Team, Cast.StudioId, "Studio"),
                },
                new AgentTemplateExpected(expected[2].Id, "Sign-off", null, null, null) { Approver = new AgentExpectedApprover(ExpectedApproverKind.Asker, null, null) },
            ], expected);
        AgentTemplateExpected draft = Assert.Single(tasks[1].Expected);
        Assert.Equal(new AgentTemplateExpected(draft.Id, "Draft", null, null, null), draft);
        Assert.Empty(tasks[2].Expected);
    }

    [Fact]
    public async Task An_approver_who_is_gone_is_told_as_gone_and_a_deleted_team_as_somebody_still_to_be_named()
    {
        TestWorkspace.Member rami = await Workspace.AddPersonToAsync("Rami Saleh", (Cast.ArtId, TeamRole.Member));
        long print = await Workspace.CreateTeamAsync("Print");
        long design = await Workspace.CreateTeamAsync("Design");
        ExpectedApprover[] approvers = [ExpectedApprover.Person(rami.Id), ExpectedApprover.Team(print), ExpectedApprover.Team(design)];
        long id = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Expected = [.. approvers.Select(approver => new TemplateExpectedForm { Name = "Hero", Approver = approver })] });
        ITeamRemovalService removals = Workspace.Server.Api<ITeamRemovalService>(Workspace.Admin.Browser);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(rami.Id, Ct);
        await removals.RetireAsync(print, Ct);
        await removals.DeleteAsync(design, Ct);

        IReadOnlyList<AgentTemplateTask> tasks = await ReadTasksAsync(id);

        Assert.Equal(
            [
                (new AgentExpectedApprover(ExpectedApproverKind.Person, rami.Id, "Rami Saleh"), true),
                (new AgentExpectedApprover(ExpectedApproverKind.Team, print, "Print"), true),
                (new AgentExpectedApprover(ExpectedApproverKind.Somebody, null, null), false),
            ], Assert.Single(tasks).Expected.Select(item => (item.Approver, item.IsApproverGone)));
    }

    [Fact]
    public async Task A_task_made_from_a_template_is_the_one_the_person_would_get()
    {
        long section = await Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = Cast.ProjectId, Name = "Doing" }, Ct);
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Description = "All **of** it", StartAfter = 0, DueAfter = 2, Assignee = TemplateAssignee.USER },
            new TemplateTaskForm { Depth = 1, Name = "Write", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) });
        await using McpClient agent = await OpenAsync(Mona);

        AgentMadeTask made = await CreateAsync(agent, new { projectId = Cast.ProjectId, sectionId = section, name = "Autumn launch", templateId = id });

        TaskDetail task = await Mona.Tasks.GetTaskAsync(made.Id, Ct);
        Assert.Equal(("Autumn launch", "All **of** it", WEDNESDAY, SUNDAY, Mona.Id, section), (task.Name, task.Description, task.StartDate, task.DueDate, task.Assignee?.Id, Assert.Single(task.Homes).SectionId));
        Assert.Equal(("Write", "Sami Nasser"), (Assert.Single(task.Subtasks).Name, task.Subtasks[0].Assignee?.Name));
        Assert.Equal((true, 0), (made.FromTemplate!.LeftOut.IsNothing, made.FromTemplate.DivertedTasks.Count));
    }

    [Fact]
    public async Task The_answer_says_what_was_left_out_and_which_tasks_went_to_an_Intake()
    {
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", FollowerIds = [Cast.Dina.Id] },
            new TemplateTaskForm { Depth = 1, Name = "Fly", StartAfter = 0, DueAfter = 2, Assignee = TemplateAssignee.Person(_air.Rami.Id, _air.Id), Repeat = new RepeatPatternForm { Kind = RepeatKind.WorkingDays } },
            new TemplateTaskForm { Depth = 1, Name = "Sort out", StartAfter = 0, DueAfter = 2, Assignee = TemplateAssignee.Team(Cast.ArtId) },
            new TemplateTaskForm { Depth = 1, Name = "Mine", Assignee = TemplateAssignee.USER },
            new TemplateTaskForm { Depth = 1, Name = "Gone", Assignee = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId) });
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Cast.Dina.Id, Ct);
        await using McpClient agent = await OpenAsync(Mona);

        TaskFromTemplate made = (await CreateAsync(agent, new { projectId = Cast.ProjectId, name = "Autumn launch", templateId = id })).FromTemplate!;

        Assert.Equal(["Dina Saleh"], made.LeftOut.Followers);
        Assert.Equal(
            [
                new DivertedTask(made.DivertedTasks[0].Id, "Fly", "Air") { IsInIntake = true, IsPersonLeftOut = true, IsDueDateRequested = true, IsStartDateLeftOut = true, IsRepeatLeftOut = true },
                new DivertedTask(made.DivertedTasks[1].Id, "Sort out", "Art") { IsInIntake = true, IsStartDateLeftOut = true },
                new DivertedTask(made.DivertedTasks[2].Id, "Gone", "Art") { IsInIntake = true, IsPersonLeftOut = true },
            ], made.DivertedTasks);
        Assert.Equal(made.DivertedTasks.Select(task => task.Id).Order(), (await Mona.Tasks.GetTaskAsync(made.TaskId, Ct)).Subtasks.Where(subtask => subtask.Name != "Mine").Select(subtask => subtask.Id).Order());
    }

    [Fact]
    public async Task A_template_of_another_project_and_anything_the_template_sets_are_refused_and_make_nothing()
    {
        long id = await Templates.CreateAsync("Launch");
        long other = await Mona.CreateProjectAsync("Other", Cast.ArtId);
        await using McpClient agent = await OpenAsync(Mona);
        await using McpClient outsider = await OpenAsync(Cast.Omar);

        await agent.AssertRefusedAsync(Refusal.UnknownTaskTemplate, Creating(new { projectId = other, name = "Autumn launch", templateId = id }));
        await outsider.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, Creating(new { projectId = Cast.ProjectId, name = "Autumn launch", templateId = id }));
        (string Property, object Value)[] parts =
        [
            ("description", "Mine"), ("requestToTeamId", _air.Id), ("dueDate", "2027-01-15"), ("startDate", "2027-01-15"), ("isMilestone", true), ("repeat", new { kind = "WorkingDays" }),
            ("links", new[] { new { url = "https://example.com/rig" } }), ("files", new[] { new { name = "rig.md", contentBase64 = "aGk=" } }),
        ];
        foreach ((string property, object value) in parts)
            await agent.AssertRefusedAsync(Refusal.AgentPartNotWithTemplate, Creating(new Dictionary<string, object> { ["projectId"] = Cast.ProjectId, ["name"] = "Autumn launch", ["templateId"] = id, [property] = value }));

        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct);
        Assert.Empty(project.Sections.SelectMany(section => section.Tasks));
        await Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = Cast.ProjectId, Visibility = ItemVisibility.Private }, Ct);
        await outsider.AssertRefusedAsync(Refusal.UnknownTaskTemplate, Creating(new { projectId = Cast.ProjectId, name = "Autumn launch", templateId = id }));
    }

    private protected override async Task PrepareAsync() => _air = await Templates.AddAirAsync();

    private static (string Tool, Dictionary<string, object?> Arguments) Creating(object task) => ("create_task", McpClientCalls.Args(new { task }));

    private static Task<AgentMadeTask> CreateAsync(McpClient agent, object task) => agent.ReadAsync<AgentMadeTask>("create_task", new { task });

    private async Task<IReadOnlyList<AgentTemplateTask>> ReadTasksAsync(long templateId)
    {
        await using McpClient reader = await OpenAsync(Cast.Omar, AgentAccess.ReadOnly);
        return (await reader.ReadAsync<AgentTaskTemplate>("get_task_template", new { templateId })).Tasks;
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);
}
