using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent makes projects and arranges their sections with, driven through the MCP endpoint.</summary>
public sealed class AgentProjectToolTests(PostgresContainer postgres) : AgentToolTestsBase(postgres)
{
    private IProjectOverviewService Overviews => Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser);

    private protected override TestWorkspace.Member Person => Cast.Mona;

    [Fact]
    public async Task An_agent_makes_a_project_with_all_it_gives_and_the_project_shows_an_agent_made_it()
    {
        AgentMadeProject made = await CreateAsync(new
        {
            teamId = Cast.ArtId,
            name = " Autumn ",
            description = "All **of** it",
            ownerId = Cast.Dina.Id,
            startDate = "2027-01-10",
            targetFinish = "2027-03-01",
            visibility = "Private",
            sections = new[] { "Plan", "Build" },
        });

        AgentProject read = await ReadAsync(made.Id);
        Assert.Equal(("Autumn", "Art", "All **of** it", ItemVisibility.Private, "Dina Saleh"), (read.Name, read.TeamName, read.Description, read.Visibility, read.Owner?.Name));
        Assert.Equal((new DateOnly(2027, 1, 10), new DateOnly(2027, 3, 1)), (read.Dates!.Start, read.Dates.TargetFinish));
        Assert.Equal(["Plan", "Build"], made.Sections.Select(section => section.Name));
        Assert.Equal(made.Sections, read.Sections);
        Assert.Null(made.FromTemplate);
        IReadOnlyList<ProjectActivityView> history = await Overviews.GetActivityAsync(made.Id, Ct);
        Assert.Equal((ActorKind.Agent, Cast.Mona.Id), (Assert.Single(history, entry => entry.Kind == ProjectActivityKind.Made).Actor.Kind, history[^1].Actor.Id));
        Assert.All(history, entry => Assert.Equal(ActorKind.Agent, entry.Actor.Kind));
    }

    [Fact]
    public async Task What_an_agent_does_to_projects_shows_in_its_persons_agent_activity_to_those_who_may_open_the_project()
    {
        long open = (await CreateAsync(new { teamId = Cast.ArtId, name = "Autumn" })).Id;
        long hidden = (await CreateAsync(new { teamId = Cast.ArtId, name = "Secret", visibility = "Private" })).Id;
        await Agent.CallOkAsync("update_project", new { update = new { projectId = open, description = "All of it" } });
        await Agent.CallOkAsync("post_status_update", new { statusUpdate = new { projectId = open, value = "Complete", title = "Week one" } });

        IReadOnlyList<AgentActionView> own = (await ActivityAsync(Cast.Mona)).Items;

        AgentActionView[] ofOpen = own.Where(action => action.Place.ProjectId == open).ToArray();
        Assert.All(ofOpen, action => Assert.Equal((AgentActionKind.ProjectChange, "Autumn", (long?)null, "Mona Al-Saud[bot]"), (action.Kind, action.Place.ProjectName, action.Place.TaskId, action.Actor.Name)));
        Assert.Superset(
            new HashSet<ProjectActivityKind> { ProjectActivityKind.Made, ProjectActivityKind.DescriptionChanged, ProjectActivityKind.StatusUpdatePosted, ProjectActivityKind.Completed },
            ofOpen.Select(action => action.ProjectChange!.Kind).ToHashSet());
        Assert.NotNull(ofOpen.Single(action => action.ProjectChange!.Kind == ProjectActivityKind.DescriptionChanged).ProjectChange!.RevisionId);
        Assert.Contains(own, action => action.Place.ProjectId == hidden);
        Assert.Equal(own.Select(AgentActionCursor.Of), (await ActivityAsync(Cast.Workspace.Admin)).Items.Select(AgentActionCursor.Of));

        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Mona.Id, Ct);

        Assert.Equal(own.Where(action => action.Place.ProjectId != hidden).Select(AgentActionCursor.Of), (await ActivityAsync(Cast.Mona)).Items.Select(AgentActionCursor.Of));
    }

    [Fact]
    public async Task What_is_left_out_starts_as_for_a_person()
    {
        foreach (ProjectKind kind in new[] { ProjectKind.Delivery, ProjectKind.Backlog })
        {
            long byPerson = await Cast.Mona.Projects.CreateProjectAsync(new NewProjectForm { Name = "Autumn", TeamId = Cast.ArtId, Kind = kind }, Ct);
            long byAgent = (await CreateAsync(new { teamId = Cast.ArtId, name = "Autumn", kind = kind.ToString() })).Id;

            ProjectSettings expected = await Cast.Mona.Projects.GetProjectSettingsAsync(byPerson, Ct);
            Assert.Equal(expected with { Id = byAgent }, await Cast.Mona.Projects.GetProjectSettingsAsync(byAgent, Ct));
            Assert.Equal((Cast.Mona.Id, 0), ((await ReadAsync(byAgent)).Owner?.Id, (await ReadAsync(byAgent)).Sections.Count));
            Assert.Equal((ProjectActivityKind.Made, ActorKind.Person), (await Overviews.GetActivityAsync(byPerson, Ct)).Select(entry => (entry.Kind, entry.Actor.Kind)).Single());
        }
    }

    [Fact]
    public async Task A_project_is_made_only_where_the_person_works_on_projects_and_whole_or_not_at_all()
    {
        await using McpClient lead = await OpenAsync(Cast.Lina);
        await using McpClient outsider = await OpenAsync(Cast.Omar);
        Assert.NotEqual(0, (await lead.ReadAsync<AgentMadeProject>("create_project", Named(new { teamId = Cast.ArtId, name = "By a lead above" }))).Id);
        int before = (await Cast.Lina.Projects.GetProjectsAsync(Ct)).Count;

        await Agent.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, Creating(new { teamId = Cast.StudioId, name = "Above" }));
        await outsider.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, Creating(new { teamId = Cast.ArtId, name = "Outside" }));
        (Refusal Expected, object Project)[] wrong =
        [
            (Refusal.ProjectDatesNeedDeliveryProject, new { teamId = Cast.ArtId, name = "Wrong", kind = "Backlog", targetFinish = "2027-03-01" }),
            (Refusal.ProjectStartAfterTargetFinish, new { teamId = Cast.ArtId, name = "Wrong", startDate = "2027-04-01", targetFinish = "2027-03-01" }),
            (Refusal.ProjectOwnerNotInTeam, new { teamId = Cast.ArtId, name = "Wrong", ownerId = Cast.Omar.Id }),
            (Refusal.MissingSectionName, new { teamId = Cast.ArtId, name = "Wrong", sections = new[] { "Plan", " " } }),
            (Refusal.MissingProjectName, new { teamId = Cast.ArtId, name = " " }),
            (Refusal.UnknownTemplateRole, new { teamId = Cast.ArtId, name = "Wrong", roles = new[] { new { roleId = 1, personId = Cast.Mona.Id } } }),
        ];
        foreach ((Refusal expected, object project) in wrong)
            await Agent.AssertRefusedAsync(expected, Creating(project));

        Assert.Equal(before, (await Cast.Lina.Projects.GetProjectsAsync(Ct)).Count);
    }

    [Fact]
    public async Task An_agent_renames_adds_and_reorders_sections_in_one_call()
    {
        IReadOnlyList<AgentNamed> first = await ChangeAsync(new { projectId = Cast.ProjectId, add = new[] { "Plan", "Build", "Ship" } });
        Assert.Equal(["Plan", "Build", "Ship"], first.Select(section => section.Name));

        IReadOnlyList<AgentNamed> second = await ChangeAsync(new
        {
            projectId = Cast.ProjectId,
            rename = new[] { new { sectionId = first[0].Id, name = "Think" } },
            add = new[] { "Draft", "Review" },
            addPlace = new { afterSectionId = first[0].Id },
            move = new object[] { new { sectionId = first[2].Id, place = new { isAtStart = true } }, new { sectionId = first[0].Id } },
        });

        Assert.Equal(["Ship", "Draft", "Review", "Build", "Think"], second.Select(section => section.Name));
        Assert.Equal(second, (await ReadAsync(Cast.ProjectId)).Sections);
        IReadOnlyList<AgentNamed> third = await ChangeAsync(new { projectId = Cast.ProjectId, add = new[] { "One", "Two" }, addPlace = new { isAtStart = true } });
        Assert.Equal(["One", "Two", "Ship"], third.Take(3).Select(section => section.Name));
    }

    [Fact]
    public async Task A_change_of_sections_that_cannot_all_be_made_changes_none()
    {
        IReadOnlyList<AgentNamed> sections = await ChangeAsync(new { projectId = Cast.ProjectId, add = new[] { "Plan", "Build" } });
        long other = await Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = await Cast.Mona.CreateProjectAsync("Other", Cast.ArtId), Name = "Elsewhere" }, Ct);
        object rename = new[] { new { sectionId = sections[0].Id, name = "Think" } };
        (Refusal Expected, object Change)[] wrong =
        [
            (Refusal.UnknownSection, new { projectId = Cast.ProjectId, rename, move = new[] { new { sectionId = other } } }),
            (Refusal.UnknownSection, new { projectId = Cast.ProjectId, rename, add = new[] { "New" }, addPlace = new { afterSectionId = other } }),
            (Refusal.UnknownSection, new { projectId = Cast.ProjectId, rename, move = new[] { new { sectionId = sections[0].Id, place = new { afterSectionId = sections[0].Id } } } }),
            (Refusal.UnknownSection, new { projectId = Cast.ProjectId, rename, add = new[] { "New" }, move = new[] { new { sectionId = 0 } } }),
            (Refusal.UnknownSection, new { projectId = Cast.ProjectId, rename, add = new[] { "New" }, move = new[] { new { sectionId = sections[0].Id, place = new { afterSectionId = 0 } } } }),
            (Refusal.MissingSectionName, new { projectId = Cast.ProjectId, rename, add = new[] { "New", "" } }),
        ];
        foreach ((Refusal expected, object change) in wrong)
            await Agent.AssertRefusedAsync(expected, ("change_sections", McpClientCalls.Args(new { change })));

        await using McpClient outsider = await OpenAsync(Cast.Omar);
        await outsider.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, ("change_sections", McpClientCalls.Args(new { change = new { projectId = Cast.ProjectId, rename } })));
        Assert.Equal(sections, (await ReadAsync(Cast.ProjectId)).Sections);
    }

    [Fact]
    public async Task Changes_of_sections_at_the_same_moment_all_land_each_block_kept_together()
    {
        await Task.WhenAll(Enumerable.Range(1, 4).Select(number => Agent.CallOkAsync("change_sections",
            new { change = new { projectId = Cast.ProjectId, add = new[] { $"{number} first", $"{number} second" }, addPlace = new { isAtStart = true } } })));

        List<string> names = (await ReadAsync(Cast.ProjectId)).Sections.Select(section => section.Name).ToList();
        Assert.Equal(8, names.Count);
        Assert.All(names.Chunk(2), block => Assert.Equal(block[0].Replace("first", "second"), block[1]));
    }

    [Fact]
    public async Task A_read_only_connection_makes_and_arranges_nothing_and_no_tool_deletes_a_project_or_section_or_changes_what_is_left_to_people()
    {
        await using McpClient reader = await OpenAsync(Cast.Mona, AgentAccess.ReadOnly);
        await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, Creating(new { teamId = Cast.ArtId, name = "Autumn" }));
        await reader.AssertRefusedAsync(Refusal.AgentIsReadOnly, ("change_sections", McpClientCalls.Args(new { change = new { projectId = Cast.ProjectId, add = new[] { "Plan" } } })));

        IList<McpClientTool> tools = await Agent.ListToolsAsync(cancellationToken: Ct);
        Assert.Equal(["change_sections", "create_project", "get_project", "get_project_template", "list_project_templates", "set_project_completed", "update_project"],
            tools.Select(tool => tool.Name).Where(name => name.Contains("project") || name.Contains("section")).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("delete", tools.Single(tool => tool.Name == "change_sections").JsonSchema.GetProperty("properties").GetRawText(), StringComparison.OrdinalIgnoreCase);
        string update = tools.Single(tool => tool.Name == "update_project").JsonSchema.GetProperty("properties").GetRawText();
        Assert.All(new[] { "visibility", "member", "review", "shift", "cadence" }, word => Assert.DoesNotContain(word, update, StringComparison.OrdinalIgnoreCase));
    }

    private static object Named(object project) => new { project };

    private static (string Tool, Dictionary<string, object?> Arguments) Creating(object project) => ("create_project", McpClientCalls.Args(Named(project)));

    private Task<AgentMadeProject> CreateAsync(object project) => Agent.ReadAsync<AgentMadeProject>("create_project", Named(project));

    private Task<AgentProject> ReadAsync(long projectId) => Agent.ReadAsync<AgentProject>("get_project", new { projectId });

    private async Task<IReadOnlyList<AgentNamed>> ChangeAsync(object change) => (await Agent.ReadAsync<AgentPage<AgentNamed>>("change_sections", new { change })).Items;

    private Task<ActivityPage<AgentActionView>> ActivityAsync(TestWorkspace.Member reader) =>
        Cast.Workspace.Server.Api<ITaskActivityService>(reader.Browser).GetByAgentsAsync(new AgentActivityQuery { PersonId = Cast.Mona.Id }, Ct);
}
