using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads project templates and makes projects from them with, driven through the MCP endpoint.</summary>
public sealed class AgentProjectTemplateToolTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task A_read_only_agent_lists_and_reads_the_project_templates_its_person_may_use()
    {
        await Templates(Cast.Mona).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = Template.Id, Description = $"Ask [](hasana:person/{Cast.Sami.Id})" }, Ct);
        await AddRuleAsync(("Greet", RuleCast.Added), RuleCast.Say("Hello"));
        await AddTaskTemplateAsync("Poster", form => (form.Tasks[0].Assignee, form.Tasks[0].Expected) = (TemplateAssignee.Role(DesignerId), [new TemplateExpectedForm { Name = "Hero", Approver = ExpectedApprover.Role(DesignerId) }]));
        await using McpClient reader = await OpenAsync(Cast.Omar, AgentAccess.ReadOnly);

        AgentPage<ProjectTemplateSummary> all = await ListAsync(reader, new { });
        AgentProjectTemplate read = await reader.ReadAsync<AgentProjectTemplate>("get_project_template", new { templateId = Template.Id });
        AgentTaskTemplate poster = await reader.ReadAsync<AgentTaskTemplate>("get_task_template", new { templateId = Assert.Single(read.TaskTemplates).Id });

        Assert.Equal((Template.Id, "Campaign", "Art"), (Assert.Single(all.Items).Id, all.Items[0].Name, all.Items[0].TeamName));
        Assert.Equal((1, 0), ((await ListAsync(reader, new { teamId = Cast.ArtId })).Items.Count, (await ListAsync(reader, new { teamId = AirId })).Items.Count));
        Assert.Equal(("Campaign", $"Ask [@Sami Nasser](hasana:person/{Cast.Sami.Id})", ProjectKind.Delivery), (read.Name, read.Description, read.Kind));
        Assert.Equal(["Build", "Designer", "Crew", "Risk", "Urgent", "Greet"],
        [
            .. read.Sections.Select(item => item.Name), .. read.Roles.Select(item => item.Name), .. read.Fields.Select(item => item.Name), .. read.Tags.Select(item => item.Name),
            .. read.Rules.Rules.Select(item => item.Name),
        ]);
        Assert.Equal((null, new AgentNamed(Template.Id, "Campaign")), (poster.Project, poster.ProjectTemplate));
        Assert.Equal((TemplateAssigneeKind.Role, "Designer"), (Assert.Single(poster.Tasks).AssigneeKind, poster.Tasks[0].AssigneeName));
        Assert.Equal(new AgentExpectedApprover(ExpectedApproverKind.Role, DesignerId, "Designer"), Assert.Single(poster.Tasks[0].Expected).Approver);

        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        form.Visibility = ItemVisibility.Private;
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);
        Assert.Empty((await ListAsync(reader, new { })).Items);
        await reader.AssertRefusedAsync(Refusal.UnknownProjectTemplate, ("get_project_template", McpClientCalls.Args(new { templateId = Template.Id })));
    }

    [Fact]
    public async Task An_agent_makes_a_project_from_a_template_and_hears_which_roles_were_skipped()
    {
        await using McpClient agent = await OpenAsync(Cast.Mona);

        AgentMadeProject made = await CreateAsync(agent, new
        {
            teamId = Cast.ArtId,
            name = "Autumn",
            templateId = Template.Id,
            startDate = "2027-01-10",
            targetFinish = "2027-03-01",
            roles = new[] { new { roleId = DesignerId, personId = Cast.Dina.Id } },
        });

        AgentProject read = await agent.ReadAsync<AgentProject>("get_project", new { projectId = made.Id });
        Assert.Equal(("Autumn", "Mona Al-Saud", new DateOnly(2027, 3, 1)), (read.Name, read.Owner?.Name, read.Dates?.TargetFinish));
        Assert.Equal(["Build"], made.Sections.Select(section => section.Name));
        Assert.Equal([("Dina Saleh", "Designer")], await RolesOfAsync(made.Id));
        Assert.Equal(["Crew"], made.FromTemplate!.SkippedRoles);
        Assert.True(made.FromTemplate.IsWhole);
        ProjectActivityView entry = Assert.Single(await Overviews.GetActivityAsync(made.Id, Ct), entry => entry.Kind == ProjectActivityKind.Made);
        Assert.Equal((ActorKind.Agent, Cast.Mona.Id), (entry.Actor.Kind, entry.Actor.Id));
    }

    [Fact]
    public async Task The_answer_says_when_the_review_rules_were_not_applied_and_names_the_owner_given()
    {
        await Templates(Cast.Sami).SetReviewRulesAsync(new TemplateReviewRulesForm { TemplateId = Template.Id, Rules = new ReviewRulesForm { ShouldCompleteOnApproval = false } }, Ct);
        TestWorkspace.Member rami = await Cast.Workspace.AddPersonToAsync("Rami Saleh", (AirId, TeamRole.Member));
        await using McpClient agent = await OpenAsync(rami);

        AgentMadeProject made = await CreateAsync(agent, new { teamId = AirId, name = "Autumn", templateId = Template.Id, ownerId = Huda.Id });

        Assert.Equal((true, "Designer, Crew"), (made.FromTemplate!.HasUsualReviewRules, string.Join(", ", made.FromTemplate.SkippedRoles)));
        Assert.Equal("Huda Karim", (await agent.ReadAsync<AgentProject>("get_project", new { projectId = made.Id })).Owner?.Name);
    }

    [Fact]
    public async Task The_answer_names_deactivated_reviewers_and_Task_templates_whose_task_nobody_gets()
    {
        await Templates(Cast.Sami).SetReviewRulesAsync(new TemplateReviewRulesForm { TemplateId = Template.Id, Rules = new ReviewRulesForm { RequiredReviewerIds = [Huda.Id] } }, Ct);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        await AddTaskTemplateAsync("Poster", form => form.Tasks[0].Assignee = TemplateAssignee.Role(DesignerId));
        await using McpClient agent = await OpenAsync(Cast.Mona);

        ProjectFromTemplate made = (await CreateAsync(agent, new { teamId = Cast.ArtId, name = "Autumn", templateId = Template.Id, roles = new[] { new { roleId = DesignerId, personId = Cast.Omar.Id } } })).FromTemplate!;

        Assert.Equal((false, "Huda Karim", "Poster"), (made.IsWhole, Assert.Single(made.LeftOutReviewers), Assert.Single(made.PartialTaskTemplates)));
    }

    [Fact]
    public async Task What_the_template_sets_and_a_team_the_person_does_not_work_in_are_refused()
    {
        await using McpClient agent = await OpenAsync(Cast.Mona);
        (string Property, object Value)[] parts = [("kind", "Backlog"), ("description", "Mine"), ("visibility", "Private"), ("sections", new[] { "Plan" })];
        foreach ((string property, object value) in parts)
        {
            Dictionary<string, object> project = new() { ["teamId"] = Cast.ArtId, ["name"] = "Autumn", ["templateId"] = Template.Id, [property] = value };
            await agent.AssertRefusedAsync(Refusal.AgentPartNotWithTemplate, ("create_project", McpClientCalls.Args(new { project })));
        }

        await agent.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, ("create_project", McpClientCalls.Args(new { project = new { teamId = AirId, name = "Autumn", templateId = Template.Id } })));
        Assert.DoesNotContain(await Cast.Mona.Projects.GetProjectsAsync(Ct), project => project.Name == "Autumn");
    }

    [Fact]
    public async Task No_tool_makes_changes_copies_or_deletes_a_template()
    {
        await using McpClient agent = await OpenAsync(Cast.Mona);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(["get_project_template", "get_task_template", "list_project_templates", "list_task_templates"], tools.Select(tool => tool.Name).Where(name => name.Contains("template")).Order(StringComparer.Ordinal));
    }

    private static Task<AgentPage<ProjectTemplateSummary>> ListAsync(McpClient agent, object arguments) => agent.ReadAsync<AgentPage<ProjectTemplateSummary>>("list_project_templates", arguments);

    private static Task<AgentMadeProject> CreateAsync(McpClient agent, object project) => agent.ReadAsync<AgentMadeProject>("create_project", new { project });

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);
}
