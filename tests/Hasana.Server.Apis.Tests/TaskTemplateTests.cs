using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Templates;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>Making, reading, changing and deleting the Task templates of a project.</summary>
public sealed class TaskTemplateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private TaskTemplateCast _templates = null!;

    private TestWorkspace.Member Mona => _cast.Mona;

    private TestWorkspace.Member Sami => _cast.Sami;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _templates = new TaskTemplateCast(_cast);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_new_template_holds_one_task_of_its_own_name()
    {
        long id = await _templates.CreateAsync("  Launch ");

        TaskTemplateDetail template = await _templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal(("Launch", "Spring release", true), (template.Name, template.Project.Name, template.CanChange));
        TemplateTaskView task = Assert.Single(template.Tasks);
        Assert.Equal((0, "Launch", "", (int?)null, (int?)null, TemplateAssignee.NOBODY), (task.Depth, task.Name, task.Description, task.StartAfter, task.DueAfter, task.Assignee));
    }

    [Fact]
    public async Task A_template_keeps_its_own_name_and_everything_of_its_task_and_of_subtasks_at_every_depth()
    {
        long id = await _templates.CreateAsync("Launch");
        TaskTemplateForm form = await _templates.FormAsync(Mona, id);
        form.Name = "Big launch";
        form.Tasks =
        [
            new() { Name = " Launch the site ", Description = "All **of** it", StartAfter = 0, DueAfter = 5, Assignee = TemplateAssignee.USER },
            new() { Depth = 1, Name = "Write", Assignee = TemplateAssignee.Person(Sami.Id, _cast.ArtId) },
            new() { Depth = 2, Name = "Draft", Description = "Short", DueAfter = 1 },
            new() { Depth = 3, Name = "Outline" },
            new() { Depth = 1, Name = "Review", Assignee = TemplateAssignee.Team(_cast.StudioId) },
        ];
        await _templates.Of(Mona).ChangeTemplateAsync(form, Ct);

        TaskTemplateDetail template = await _templates.Of(Sami).GetTemplateAsync(id, Ct);
        Assert.Equal("Big launch", template.Name);
        Assert.Equal(
            [
                (0, "Launch the site", "All **of** it", 0, 5, TemplateAssignee.USER, null, null),
                (1, "Write", "", null, null, TemplateAssignee.Person(Sami.Id, _cast.ArtId), "Sami Nasser", "Art"),
                (2, "Draft", "Short", null, 1, TemplateAssignee.NOBODY, null, null),
                (3, "Outline", "", null, null, TemplateAssignee.NOBODY, null, null),
                (1, "Review", "", null, null, TemplateAssignee.Team(_cast.StudioId), null, "Studio"),
            ],
            template.Tasks.Select(task => (task.Depth, task.Name, task.Description, task.StartAfter, task.DueAfter, task.Assignee, task.PersonName, task.TeamName)));
        Assert.Equal("<p dir=\"ltr\">All <strong>of</strong> it</p>\n", template.Tasks[0].DescriptionHtml);

        TaskTemplateSummary listed = Assert.Single((await _templates.Of(Mona).GetTemplatesAsync(_cast.ProjectId, Ct)).Templates);
        Assert.Equal(new TaskTemplateSummary(id, "Big launch", "Launch the site", 4), listed);
    }

    [Fact]
    public async Task Whoever_works_on_the_project_makes_changes_and_deletes_templates_and_a_reader_only_reads_them()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Guest", (_cast.ArtId, TeamRole.Guest));
        long id = await _templates.CreateAsync("Launch");
        TaskTemplateForm content = await _templates.FormAsync(Mona, id);

        foreach (TestWorkspace.Member editor in new[] { Mona, Sami, _cast.Dina, _cast.Lina })
        {
            long own = await _templates.CreateAsync(editor, $"By {editor.Id}");
            await _templates.Of(editor).ChangeTemplateAsync(await _templates.FormAsync(editor, own), Ct);
            Assert.True((await _templates.Of(editor).GetTemplatesAsync(_cast.ProjectId, Ct)).CanChange);
            await _templates.Of(editor).DeleteTemplateAsync(own, Ct);
        }

        foreach (TestWorkspace.Member reader in new[] { _cast.Omar, guest })
        {
            ITaskTemplateService templates = _templates.Of(reader);
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _templates.CreateAsync(reader, "Mine"));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => templates.ChangeTemplateAsync(content, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => templates.DeleteTemplateAsync(id, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _templates.UseAsync(reader, id));
            ProjectTaskTemplates listed = await templates.GetTemplatesAsync(_cast.ProjectId, Ct);
            TaskTemplateDetail read = await templates.GetTemplateAsync(id, Ct);
            Assert.Equal((false, 1, false, null), (listed.CanChange, listed.Templates.Count, read.CanChange, read.LastChange));
        }
    }

    [Fact]
    public async Task The_templates_of_a_project_someone_may_not_read_are_unknown_to_them()
    {
        long hidden = await Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));
        long id = await _templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Launch" }, Ct);
        TaskTemplateForm content = await _templates.FormAsync(Mona, id);
        ITaskTemplateService templates = _templates.Of(_cast.Omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => templates.GetTemplatesAsync(hidden, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.GetTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.ChangeTemplateAsync(content, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.DeleteTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => _templates.UseAsync(_cast.Omar, id));
    }

    [Fact]
    public async Task An_agent_uses_a_template_and_makes_changes_and_deletes_none()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long team = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Lead));
        long project = await lead.CreateProjectAsync("Posters", team);
        ITaskTemplateService templates = workspace.Server.Api<ITaskTemplateService>(lead.Browser);
        long id = await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = project, Name = "Poster" }, Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        foreach ((string tool, Dictionary<string, object?> arguments) in new (string, Dictionary<string, object?>)[]
                 {
                     ("test_make_task_template", new() { ["projectId"] = project, ["name"] = "Banner" }),
                     ("test_rename_task_template", new() { ["templateId"] = id, ["name"] = "Banner" }),
                     ("test_delete_task_template", new() { ["templateId"] = id }),
                 })
        {
            CallToolResult refused = await agent.CallToolAsync(tool, arguments, cancellationToken: Ct);
            Assert.Equal("Refused: TaskTemplateChangeNotForAgents.", Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text);
        }

        Assert.Equal(["Poster"], (await templates.GetTemplatesAsync(project, Ct)).Templates.Select(template => template.Name));
        CallToolResult used = await agent.CallToolAsync("test_use_task_template", new Dictionary<string, object?> { ["templateId"] = id, ["name"] = "Spring poster" }, cancellationToken: Ct);
        Assert.False(used.IsError ?? false);
        Assert.Contains((await lead.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).Sections.SelectMany(section => section.Tasks), task => task.Name == "Spring poster");
    }

    [Fact]
    public async Task Templates_are_listed_by_name()
    {
        foreach (string name in new[] { "video", "Banner", "Event" })
            await _templates.CreateAsync(name);

        Assert.Equal(["Banner", "Event", "video"], (await _templates.Of(Mona).GetTemplatesAsync(_cast.ProjectId, Ct)).Templates.Select(template => template.Name));
    }

    [Fact]
    public async Task A_template_holds_at_most_a_hundred_subtasks_each_under_one_before_it_with_dates_and_an_assignee_it_can_have()
    {
        long id = await _templates.CreateAsync("Launch");

        await AssertRefusedAsync(Refusal.MissingTaskTemplateName, form => form.Name = " ");
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, form => form.Tasks.Clear());
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, form => form.Tasks[0].Depth = 1);
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, form => form.Tasks.Add(new TemplateTaskForm { Name = "Second", Depth = 0 }));
        await AssertRefusedAsync(Refusal.InvalidTemplateTasks, form => form.Tasks.Add(new TemplateTaskForm { Name = "Too deep", Depth = 2 }));
        await AssertRefusedAsync(Refusal.InvalidTemplateAssignee, form => form.Tasks[0].Assignee = new TemplateAssignee(TemplateAssigneeKind.Person, Sami.Id));
        await AssertRefusedAsync(Refusal.MissingTaskName, form => form.Tasks.Add(new TemplateTaskForm { Name = " ", Depth = 1 }));
        await AssertRefusedAsync(Refusal.TooManyTemplateSubtasks, form => AddSubtasks(form, 101));
        await AssertRefusedAsync(Refusal.InvalidTemplateDays, form => form.Tasks[0].DueAfter = -1);
        await AssertRefusedAsync(Refusal.InvalidTemplateDays, form => form.Tasks[0].DueAfter = 1000);
        await AssertRefusedAsync(Refusal.StartDateNeedsDueDate, form => form.Tasks[0].StartAfter = 1);
        await AssertRefusedAsync(Refusal.StartDateAfterDueDate, form => (form.Tasks[0].StartAfter, form.Tasks[0].DueAfter) = (3, 2));
        await AssertRefusedAsync(Refusal.UnknownTeam, form => form.Tasks[0].Assignee = TemplateAssignee.Team(TestWorkspace.UNKNOWN_ID));
        await AssertRefusedAsync(Refusal.AssigneeNotInTeam, form => form.Tasks[0].Assignee = TemplateAssignee.Person(Sami.Id, _cast.StudioId));

        TaskTemplateForm full = await _templates.FormAsync(Mona, id);
        AddSubtasks(full, 100);
        await _templates.Of(Mona).ChangeTemplateAsync(full, Ct);
        Assert.Equal(101, (await _templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks.Count);

        async Task AssertRefusedAsync(Refusal expected, Action<TaskTemplateForm> change)
        {
            TaskTemplateForm form = await _templates.FormAsync(Mona, id);
            change(form);
            await TestWorkspace.AssertRefusedAsync(expected, () => _templates.Of(Mona).ChangeTemplateAsync(form, Ct));
        }

        static void AddSubtasks(TaskTemplateForm form, int count) =>
            form.Tasks.AddRange(Enumerable.Range(1, count).Select(number => new TemplateTaskForm { Name = $"Step {number}", Depth = 1 }));
    }

    [Fact]
    public async Task Someone_who_left_the_team_or_was_deactivated_stays_in_the_template_marked_as_gone_and_cannot_be_added()
    {
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        long id = await _templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(huda.Id, _cast.ArtId) },
            new TemplateTaskForm { Name = "Write", Depth = 1, Assignee = TemplateAssignee.Person(_cast.Dina.Id, _cast.ArtId) },
            new TemplateTaskForm { Name = "Check", Depth = 1, Assignee = TemplateAssignee.Person(Sami.Id, _cast.ArtId) });
        await _cast.Workspace.Admin.Teams.RemoveMemberAsync(_cast.ArtId, _cast.Dina.Id, Ct);
        await _cast.Workspace.Server.Api<IPersonService>(_cast.Workspace.Admin.Browser).DeactivateAsync(huda.Id, Ct);

        TaskTemplateDetail template = await _templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal([("Huda Karim", true), ("Dina Saleh", true), ("Sami Nasser", false)], template.Tasks.Select(task => (task.PersonName, task.IsPersonGone)));

        await _templates.Of(Mona).ChangeTemplateAsync(TaskTemplateForm.From(template), Ct);
        long other = await _templates.CreateAsync("Other");
        TaskTemplateForm form = await _templates.FormAsync(Mona, other);
        form.Tasks[0].Assignee = TemplateAssignee.Person(huda.Id, _cast.ArtId);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => _templates.Of(Mona).ChangeTemplateAsync(form, Ct));
    }

    [Fact]
    public async Task A_save_that_adds_people_the_teams_no_longer_have_or_an_unknown_team_names_them()
    {
        TemplateAssignee dina = TemplateAssignee.Person(_cast.Dina.Id, _cast.ArtId);
        long id = await _templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(Sami.Id, _cast.ArtId) },
            new TemplateTaskForm { Name = "Write", Depth = 1, Assignee = dina });
        TaskTemplateForm mine = await _templates.FormAsync(Mona, id);
        TaskTemplateForm his = await _templates.FormAsync(Sami, id);
        await _cast.Workspace.Admin.Teams.RemoveMemberAsync(_cast.ArtId, _cast.Dina.Id, Ct);
        his.Tasks[1].Assignee = TemplateAssignee.NOBODY;
        await _templates.Of(Sami).ChangeTemplateAsync(his, Ct);
        mine.Version = (await _templates.Of(Mona).GetTemplateAsync(id, Ct)).Version;

        await AssertNamedAsync(Refusal.AssigneeNotInTeam, dina);

        TemplateAssignee unknown = TemplateAssignee.Team(TestWorkspace.UNKNOWN_ID);
        mine.Tasks[1].Assignee = unknown;
        await AssertNamedAsync(Refusal.UnknownTeam, unknown);

        async Task AssertNamedAsync(Refusal reason, TemplateAssignee assignee)
        {
            TemplateAssigneesRefusedException refused = await Assert.ThrowsAsync<TemplateAssigneesRefusedException>(() => _templates.Of(Mona).ChangeTemplateAsync(mine, Ct));
            Assert.Equal((reason, reason), (refused.Reason, refused.Refusal.Reason));
            Assert.Equal([assignee], refused.Refusal.Assignees);
        }
    }

    [Fact]
    public async Task A_save_over_a_version_someone_else_replaced_is_refused_and_so_is_the_later_of_two_at_once()
    {
        long id = await _templates.CreateAsync("Launch");
        TaskTemplateForm hers = await _templates.FormAsync(Mona, id);
        TaskTemplateForm his = await _templates.FormAsync(Sami, id);
        Refusal?[] outcomes = new Refusal?[2];

        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => _templates.Of(Mona).ChangeTemplateAsync(hers, Ct)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => _templates.Of(Sami).ChangeTemplateAsync(his, Ct)));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome == Refusal.TaskTemplateSavedMeanwhile);
        his.Version = hers.Version = (await _templates.Of(Mona).GetTemplateAsync(id, Ct)).Version;
        his.Name = "His";
        await _templates.Of(Sami).ChangeTemplateAsync(his, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskTemplateSavedMeanwhile, () => _templates.Of(Mona).ChangeTemplateAsync(hers, Ct));
        Assert.Equal("His", (await _templates.Of(Mona).GetTemplateAsync(id, Ct)).Name);
    }

    [Fact]
    public async Task A_project_holds_at_most_fifty_templates_even_when_two_people_make_the_last_at_once()
    {
        for (int number = 1; number < TaskTemplate.MAX_PER_PROJECT; number++)
            await _templates.CreateAsync($"Template {number}");

        Refusal?[] outcomes = new Refusal?[2];
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => _templates.CreateAsync(Mona, "The last")),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => _templates.CreateAsync(Sami, "The last")));

        Assert.Equal([null, Refusal.TooManyTaskTemplates], outcomes.Order());
        Assert.Equal(50, (await _templates.Of(Mona).GetTemplatesAsync(_cast.ProjectId, Ct)).Templates.Count);
    }

    [Fact]
    public async Task Those_who_may_change_a_template_read_who_changed_it_last_and_using_it_changes_nothing()
    {
        long id = await _templates.CreateAsync("Launch");
        DateTimeOffset madeAt = _cast.Workspace.Server.Clock.GetUtcNow();
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await _templates.UseAsync(Sami, id);

        Assert.Equal(new TemplateChange("Mona Al-Saud", madeAt, true), (await _templates.Of(Sami).GetTemplateAsync(id, Ct)).LastChange);

        await _templates.Of(Sami).ChangeTemplateAsync(await _templates.FormAsync(Sami, id), Ct);

        Assert.Equal(new TemplateChange("Sami Nasser", _cast.Workspace.Server.Clock.GetUtcNow(), false), (await _templates.Of(Mona).GetTemplateAsync(id, Ct)).LastChange);
    }

    [Fact]
    public async Task Project_activity_tells_nothing_of_templates()
    {
        IProjectOverviewService activity = _cast.Workspace.Server.Api<IProjectOverviewService>(Mona.Browser);
        int before = (await activity.GetActivityAsync(_cast.ProjectId, Ct)).Count;
        long id = await _templates.CreateAsync("Launch");
        await _templates.Of(Mona).ChangeTemplateAsync(await _templates.FormAsync(Mona, id), Ct);
        await _templates.Of(Mona).DeleteTemplateAsync(id, Ct);

        Assert.Equal(before, (await activity.GetActivityAsync(_cast.ProjectId, Ct)).Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => _templates.Of(Mona).GetTemplateAsync(id, Ct));
    }
}
