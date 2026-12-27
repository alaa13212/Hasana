using Hasana.Application.Changes;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Hasana.Server.Apis.Tests.Extensions;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>Making, reading, changing and deleting the Task templates of a project.</summary>
public sealed class TaskTemplateTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    [Fact]
    public async Task A_new_template_holds_one_task_of_its_own_name()
    {
        long id = await Templates.CreateAsync("  Launch ");

        TaskTemplateDetail template = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal(("Launch", "Spring release", true), (template.Name, template.Project.Name, template.CanChange));
        TemplateTaskView task = Assert.Single(template.Tasks);
        Assert.Equal((0, "Launch", "", (int?)null, (int?)null, TemplateAssignee.NOBODY), (task.Depth, task.Name, task.Description, task.StartAfter, task.DueAfter, task.Assignee));
    }

    [Fact]
    public async Task A_template_keeps_its_own_name_and_everything_of_its_task_and_of_subtasks_at_every_depth()
    {
        long id = await Templates.CreateAsync("Launch");
        TaskTemplateForm form = await Templates.FormAsync(Mona, id);
        form.Name = "Big launch";
        form.Tasks =
        [
            new() { Name = " Launch the site ", Description = "All **of** it", StartAfter = 0, DueAfter = 5, Assignee = TemplateAssignee.USER },
            new() { Depth = 1, Name = "Write", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) },
            new() { Depth = 2, Name = "Draft", Description = "Short", DueAfter = 1 },
            new() { Depth = 3, Name = "Outline" },
            new() { Depth = 1, Name = "Review", Assignee = TemplateAssignee.Team(Cast.StudioId) },
        ];
        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);

        TaskTemplateDetail template = await Templates.Of(Sami).GetTemplateAsync(id, Ct);
        Assert.Equal("Big launch", template.Name);
        Assert.Equal(
            [
                (0, "Launch the site", "All **of** it", 0, 5, TemplateAssignee.USER, null, null),
                (1, "Write", "", null, null, TemplateAssignee.Person(Sami.Id, Cast.ArtId), "Sami Nasser", "Art"),
                (2, "Draft", "Short", null, 1, TemplateAssignee.NOBODY, null, null),
                (3, "Outline", "", null, null, TemplateAssignee.NOBODY, null, null),
                (1, "Review", "", null, null, TemplateAssignee.Team(Cast.StudioId), null, "Studio"),
            ],
            template.Tasks.Select(task => (task.Depth, task.Name, task.Description, task.StartAfter, task.DueAfter, task.Assignee, task.PersonName, task.TeamName)));
        Assert.Equal("<p dir=\"ltr\">All <strong>of</strong> it</p>\n", template.Tasks[0].DescriptionHtml);

        TaskTemplateSummary listed = Assert.Single((await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates);
        Assert.Equal(new TaskTemplateSummary(id, "Big launch", "Launch the site", 4), listed);
    }

    [Fact]
    public async Task The_description_of_a_saved_task_saves_by_itself_beside_a_form_that_is_open_and_marks_who_changed_the_template()
    {
        long id = await Templates.CreateAsync("Launch");
        TaskTemplateForm open = await Templates.FormAsync(Mona, id);
        TemplateTaskDescriptionForm words = new() { TemplateId = id, TemplateTaskId = open.Tasks[0].Key, Description = "Ship **it**" };

        SavedDescription saved = await Templates.Of(Sami).DescribeTaskAsync(words, Ct);
        open.Name = "Launch day";
        open.Tasks.Add(new TemplateTaskForm { Depth = 1, Name = "Write", Description = "New" });
        await Templates.Of(Mona).ChangeTemplateAsync(open, Ct);
        TaskTemplateDetail changed = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        await Templates.Of(Sami).DescribeTaskAsync(words, Ct);

        Assert.Equal(("Ship **it**", "<p dir=\"ltr\">Ship <strong>it</strong></p>\n"), (saved.Description, saved.DescriptionHtml));
        Assert.Equal(("Launch day", "Mona Al-Saud"), (changed.Name, changed.LastChange!.Name));
        Assert.Equal(["Ship **it**", "New"], changed.Tasks.Select(task => task.Description));
        Assert.Equal(saved.Version, changed.Tasks[0].DescriptionVersion);

        words.Description = "Ship **all**";
        await Templates.Of(Sami).DescribeTaskAsync(words, Ct);
        TaskTemplateDetail described = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal(("Ship **all**", "Sami Nasser", changed.Version), (described.Tasks[0].Description, described.LastChange!.Name, described.Version));
    }

    [Fact]
    public async Task The_description_of_a_task_the_template_does_not_hold_or_the_person_may_not_change_is_refused()
    {
        long id = await Templates.CreateAsync("Launch");
        long other = await Templates.CreateAsync("Other");
        long task = (await Templates.FormAsync(Mona, id)).Tasks[0].Key;
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Gus Guest", (Cast.ArtId, TeamRole.Guest));

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidTemplateTasks,
            () => Templates.Of(Mona).DescribeTaskAsync(new TemplateTaskDescriptionForm { TemplateId = other, TemplateTaskId = task, Description = "x" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => Templates.Of(guest).DescribeTaskAsync(new TemplateTaskDescriptionForm { TemplateId = id, TemplateTaskId = task, Description = "x" }, Ct));
    }

    [Fact]
    public async Task Whoever_works_on_the_project_makes_changes_and_deletes_templates_and_a_reader_only_reads_them()
    {
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Gus Guest", (Cast.ArtId, TeamRole.Guest));
        long id = await Templates.CreateAsync("Launch");
        TaskTemplateForm content = await Templates.FormAsync(Mona, id);

        foreach (TestWorkspace.Member editor in new[] { Mona, Sami, Cast.Dina, Cast.Lina })
        {
            long own = await Templates.CreateAsync(editor, $"By {editor.Id}");
            await Templates.Of(editor).ChangeTemplateAsync(await Templates.FormAsync(editor, own), Ct);
            Assert.True((await Templates.Of(editor).GetTemplatesAsync(Cast.ProjectId, Ct)).CanChange);
            await Templates.Of(editor).DeleteTemplateAsync(own, Ct);
        }

        foreach (TestWorkspace.Member reader in new[] { Cast.Omar, guest })
        {
            ITaskTemplateService templates = Templates.Of(reader);
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates.CreateAsync(reader, "Mine"));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => templates.ChangeTemplateAsync(content, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => templates.DeleteTemplateAsync(id, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates.UseAsync(reader, id));
            ProjectTaskTemplates listed = await templates.GetTemplatesAsync(Cast.ProjectId, Ct);
            TaskTemplateDetail read = await templates.GetTemplateAsync(id, Ct);
            Assert.Equal((false, 1, false, null), (listed.CanChange, listed.Templates.Count, read.CanChange, read.LastChange));
        }
    }

    [Fact]
    public async Task The_templates_of_a_project_someone_may_not_read_are_unknown_to_them()
    {
        long hidden = await Mona.CreateProjectAsync("Secret", (Cast.ArtId, ItemVisibility.Private));
        long id = await Templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Launch" }, Ct);
        TaskTemplateForm content = await Templates.FormAsync(Mona, id);
        ITaskTemplateService templates = Templates.Of(Cast.Omar);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => templates.GetTemplatesAsync(hidden, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = hidden, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.GetTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.ChangeTemplateAsync(content, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => templates.DeleteTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => Templates.UseAsync(Cast.Omar, id));
    }

    [Fact]
    public async Task An_agent_uses_a_template_and_makes_changes_and_deletes_none()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(Postgres);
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
            await Templates.CreateAsync(name);

        Assert.Equal(["Banner", "Event", "video"], (await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates.Select(template => template.Name));
    }

    [Fact]
    public async Task A_template_holds_at_most_a_hundred_subtasks_each_under_one_before_it_with_dates_and_an_assignee_it_can_have()
    {
        long id = await Templates.CreateAsync("Launch");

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
        await AssertRefusedAsync(Refusal.AssigneeNotInTeam, form => form.Tasks[0].Assignee = TemplateAssignee.Person(Sami.Id, Cast.StudioId));

        TaskTemplateForm full = await Templates.FormAsync(Mona, id);
        AddSubtasks(full, 100);
        await Templates.Of(Mona).ChangeTemplateAsync(full, Ct);
        Assert.Equal(101, (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Tasks.Count);

        async Task AssertRefusedAsync(Refusal expected, Action<TaskTemplateForm> change)
        {
            TaskTemplateForm form = await Templates.FormAsync(Mona, id);
            change(form);
            await TestWorkspace.AssertRefusedAsync(expected, () => Templates.Of(Mona).ChangeTemplateAsync(form, Ct));
        }

        static void AddSubtasks(TaskTemplateForm form, int count) =>
            form.Tasks.AddRange(Enumerable.Range(1, count).Select(number => new TemplateTaskForm { Name = $"Step {number}", Depth = 1 }));
    }

    [Fact]
    public async Task Someone_who_left_the_team_or_was_deactivated_stays_in_the_template_marked_as_gone_and_cannot_be_added()
    {
        TestWorkspace.Member huda = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.ArtId, TeamRole.Member));
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(huda.Id, Cast.ArtId) },
            new TemplateTaskForm { Name = "Write", Depth = 1, Assignee = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId) },
            new TemplateTaskForm { Name = "Check", Depth = 1, Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) });
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(huda.Id, Ct);

        TaskTemplateDetail template = await Templates.Of(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal([("Huda Karim", true), ("Dina Saleh", true), ("Sami Nasser", false)], template.Tasks.Select(task => (task.PersonName, task.IsPersonGone)));

        await Templates.Of(Mona).ChangeTemplateAsync(TaskTemplateForm.From(template), Ct);
        long other = await Templates.CreateAsync("Other");
        TaskTemplateForm form = await Templates.FormAsync(Mona, other);
        form.Tasks[0].Assignee = TemplateAssignee.Person(huda.Id, Cast.ArtId);
        await TestWorkspace.AssertRefusedAsync(Refusal.AssigneeNotInTeam, () => Templates.Of(Mona).ChangeTemplateAsync(form, Ct));
    }

    [Fact]
    public async Task A_save_that_adds_people_the_teams_no_longer_have_or_an_unknown_team_names_them()
    {
        TemplateAssignee dina = TemplateAssignee.Person(Cast.Dina.Id, Cast.ArtId);
        long id = await Templates.CreateOfAsync(
            new TemplateTaskForm { Name = "Launch", Assignee = TemplateAssignee.Person(Sami.Id, Cast.ArtId) },
            new TemplateTaskForm { Name = "Write", Depth = 1, Assignee = dina });
        TaskTemplateForm mine = await Templates.FormAsync(Mona, id);
        TaskTemplateForm his = await Templates.FormAsync(Sami, id);
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);
        his.Tasks[1].Assignee = TemplateAssignee.NOBODY;
        await Templates.Of(Sami).ChangeTemplateAsync(his, Ct);
        mine.Version = (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Version;

        await AssertNamedAsync(Refusal.AssigneeNotInTeam, dina);

        TemplateAssignee unknown = TemplateAssignee.Team(TestWorkspace.UNKNOWN_ID);
        mine.Tasks[1].Assignee = unknown;
        await AssertNamedAsync(Refusal.UnknownTeam, unknown);

        async Task AssertNamedAsync(Refusal reason, TemplateAssignee assignee)
        {
            TemplateAssigneesRefusedException refused = await Assert.ThrowsAsync<TemplateAssigneesRefusedException>(() => Templates.Of(Mona).ChangeTemplateAsync(mine, Ct));
            Assert.Equal((reason, reason), (refused.Reason, refused.Refusal.Reason));
            Assert.Equal([assignee], refused.Refusal.Assignees);
        }
    }

    [Fact]
    public async Task A_save_over_a_version_someone_else_replaced_is_refused_and_so_is_the_later_of_two_at_once()
    {
        long id = await Templates.CreateAsync("Launch");
        TaskTemplateForm hers = await Templates.FormAsync(Mona, id);
        TaskTemplateForm his = await Templates.FormAsync(Sami, id);
        Refusal?[] outcomes = new Refusal?[2];

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => Templates.Of(Mona).ChangeTemplateAsync(hers, Ct)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => Templates.Of(Sami).ChangeTemplateAsync(his, Ct)));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome == Refusal.TaskTemplateSavedMeanwhile);
        his.Version = hers.Version = (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Version;
        his.Name = "His";
        await Templates.Of(Sami).ChangeTemplateAsync(his, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskTemplateSavedMeanwhile, () => Templates.Of(Mona).ChangeTemplateAsync(hers, Ct));
        Assert.Equal("His", (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).Name);
    }

    [Fact]
    public async Task A_project_holds_at_most_fifty_templates_even_when_two_people_make_the_last_at_once()
    {
        for (int number = 1; number < TaskTemplate.MAX_PER_PROJECT; number++)
            await Templates.CreateAsync($"Template {number}");

        Refusal?[] outcomes = new Refusal?[2];
        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => Templates.CreateAsync(Mona, "The last")),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => Templates.CreateAsync(Sami, "The last")));

        Assert.Equal([null, Refusal.TooManyTaskTemplates], outcomes.Order());
        Assert.Equal(50, (await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates.Count);
    }

    [Fact]
    public async Task Those_who_may_change_a_template_read_who_changed_it_last_and_using_it_changes_nothing()
    {
        long id = await Templates.CreateAsync("Launch");
        DateTimeOffset madeAt = Cast.Workspace.Server.Clock.GetUtcNow();
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await Templates.UseAsync(Sami, id);

        Assert.Equal(new LastChange("Mona Al-Saud", madeAt, true), (await Templates.Of(Sami).GetTemplateAsync(id, Ct)).LastChange);

        await Templates.Of(Sami).ChangeTemplateAsync(await Templates.FormAsync(Sami, id), Ct);

        Assert.Equal(new LastChange("Sami Nasser", Cast.Workspace.Server.Clock.GetUtcNow(), false), (await Templates.Of(Mona).GetTemplateAsync(id, Ct)).LastChange);
    }

    [Fact]
    public async Task Project_activity_tells_nothing_of_templates()
    {
        IProjectOverviewService activity = Cast.Workspace.Server.Api<IProjectOverviewService>(Mona.Browser);
        int before = (await activity.GetActivityAsync(Cast.ProjectId, Ct)).Count;
        long id = await Templates.CreateAsync("Launch");
        await Templates.Of(Mona).ChangeTemplateAsync(await Templates.FormAsync(Mona, id), Ct);
        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);

        Assert.Equal(before, (await activity.GetActivityAsync(Cast.ProjectId, Ct)).Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => Templates.Of(Mona).GetTemplateAsync(id, Ct));
    }
}
