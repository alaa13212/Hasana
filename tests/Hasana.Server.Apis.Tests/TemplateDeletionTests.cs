using System.Text.Json;
using Hasana.Application.Deletion;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Deletion;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting Task templates and project templates, bringing them back and removing them for good.</summary>
public sealed class TemplateDeletionTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private IDeletionService Deletions => Workspace.Server.Api<IDeletionService>(Workspace.Admin.Browser);

    [Fact]
    public async Task Only_an_admin_restores_a_Task_template_and_it_is_exactly_as_it_was()
    {
        long id = await Templates.CreateOfAsync(new TemplateTaskForm { Name = "Launch", Description = "Tell **everyone**" }, new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" });
        await AddFileAsync(id);
        long made = await Templates.UseAsync(Mona, id);
        TaskTemplateForm before = await Templates.FormAsync(Mona, id);
        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);

        Assert.Empty((await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => Templates.UseAsync(Mona, id));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Workspace.Server.Api<IDeletionService>(Mona.Browser).RestoreAsync(Deleted(DeletedKind.TaskTemplate, id), Ct));
        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct));
        Assert.Equal((DeletedKind.TaskTemplate, id, "Launch", "Spring release", Mona.Id, null), (listed.Kind, listed.Id, listed.Name, listed.WithinName, listed.DeletedBy.Id, listed.DeletedWithin));

        await RestoreAsync(DeletedKind.TaskTemplate, id);

        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(await Templates.FormAsync(Mona, id)));
        Assert.Equal("Autumn launch", (await Mona.Tasks.GetTaskAsync(made, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => RestoreAsync(DeletedKind.TaskTemplate, id));
    }

    [Fact]
    public async Task A_full_project_does_not_stop_the_restore_of_a_Task_template()
    {
        long id = await Templates.CreateAsync("Launch");
        await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);
        foreach (int number in Enumerable.Range(1, TaskTemplate.MAX_PER_PROJECT))
            await Templates.CreateAsync($"Template {number}");

        await RestoreAsync(DeletedKind.TaskTemplate, id);

        Assert.Equal(TaskTemplate.MAX_PER_PROJECT + 1, (await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates.Count);
    }

    [Fact]
    public async Task A_project_takes_its_Task_templates_along_and_one_deleted_before_it_waits_for_it()
    {
        long early = await Templates.CreateAsync("Early");
        long along = await Templates.CreateAsync("Along");
        await Templates.Of(Mona).DeleteTemplateAsync(early, Ct);
        await Workspace.Server.Api<IDeletionService>(Sami.Browser).DeleteProjectAsync(Cast.ProjectId, Ct);

        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct), item => item.Kind != DeletedKind.Project);
        Assert.Equal((early, new DeletedContainer(DeletedKind.Project, "Spring release")), (listed.Id, listed.DeletedWithin));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeletedWithin, () => RestoreAsync(DeletedKind.TaskTemplate, early));

        await RestoreAsync(DeletedKind.Project, Cast.ProjectId);
        Assert.Equal([along], (await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates.Select(template => template.Id));
        await RestoreAsync(DeletedKind.TaskTemplate, early);
        Assert.Equal(2, (await Templates.Of(Mona).GetTemplatesAsync(Cast.ProjectId, Ct)).Templates.Count);
    }

    [Fact]
    public async Task A_project_template_returns_with_its_Task_templates_and_the_projects_made_from_it_stay()
    {
        long id = await CreateProjectTemplateAsync();
        long held = await AddToProjectTemplateAsync(id, "Launch");
        ProjectFromTemplate made = await ProjectTemplates(Mona).CreateProjectAsync(new ProjectFromTemplateForm { TemplateId = id, Name = "Autumn", TeamId = Cast.ArtId, OwnerId = Mona.Id }, Ct);
        await ProjectTemplates(Mona).DeleteTemplateAsync(id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => ProjectTemplates(Mona).GetTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => Templates.Of(Mona).GetTemplateAsync(held, Ct));
        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct));
        Assert.Equal((DeletedKind.ProjectTemplate, id, "Campaign", "Art"), (listed.Kind, listed.Id, listed.Name, listed.WithinName));
        Assert.Equal("Autumn", (await Mona.Projects.GetProjectAsync(new Application.Projects.ProjectQuery { ProjectId = made.ProjectId }, Ct)).Name);

        await RestoreAsync(DeletedKind.ProjectTemplate, id);

        Assert.Equal("Campaign", (await ProjectTemplates(Mona).GetTemplateAsync(id, Ct)).Name);
        Assert.Equal("Launch", (await Templates.Of(Mona).GetTemplateAsync(held, Ct)).Name);
    }

    [Fact]
    public async Task A_Task_template_deleted_before_its_project_template_names_it_to_restore_first()
    {
        long id = await CreateProjectTemplateAsync();
        long held = await AddToProjectTemplateAsync(id, "Launch");
        await Templates.Of(Mona).DeleteTemplateAsync(held, Ct);
        Assert.Equal(("Campaign", null), Assert.Single((await Deletions.GetDeletedAsync(Ct)).Select(item => (item.WithinName, item.DeletedWithin))));
        await ProjectTemplates(Mona).DeleteTemplateAsync(id, Ct);

        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.TaskTemplate);
        Assert.Equal(new DeletedContainer(DeletedKind.ProjectTemplate, "Campaign"), listed.DeletedWithin);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeletedWithin, () => RestoreAsync(DeletedKind.TaskTemplate, held));

        await RestoreAsync(DeletedKind.ProjectTemplate, id);
        await RestoreAsync(DeletedKind.TaskTemplate, held);
        Assert.Equal("Launch", (await Templates.Of(Mona).GetTemplateAsync(held, Ct)).Name);
    }

    [Fact]
    public async Task Templates_are_gone_after_30_days_or_at_once_when_an_admin_purges_them_with_what_they_hold()
    {
        long launch = await Templates.CreateAsync("Launch");
        long purged = await Templates.CreateAsync("Purged");
        long project = await CreateProjectTemplateAsync();
        long held = await AddToProjectTemplateAsync(project, "Held");
        foreach (long id in new[] { launch, purged, held })
        {
            await AddFileAsync(id);
            if (id != held)
                await Templates.Of(Mona).DeleteTemplateAsync(id, Ct);
        }

        await ProjectTemplates(Mona).DeleteTemplateAsync(project, Ct);
        await Deletions.PurgeAsync(Deleted(DeletedKind.TaskTemplate, purged), Ct);
        Assert.Equal([launch, held], await StoredAsync());

        Workspace.Server.Clock.Advance(TimeSpan.FromDays(DeletionRetention.DAYS) - TimeSpan.FromHours(1));
        await PurgeExpiredAsync();
        Assert.Equal([launch, held], await StoredAsync());
        Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await PurgeExpiredAsync();

        Assert.Empty(await StoredAsync());
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.False(await db.ProjectTemplates.IgnoreQueryFilters().AnyAsync(Ct));
        Assert.False(await db.Attachments.IgnoreQueryFilters().AnyAsync(Ct));
    }

    [Fact]
    public async Task Two_people_deleting_a_project_template_at_once_delete_it_once()
    {
        long id = await CreateProjectTemplateAsync();

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => ProjectTemplates(Mona).DeleteTemplateAsync(id, Ct)), TestWorkspace.OutcomeAsync(() => ProjectTemplates(Sami).DeleteTemplateAsync(id, Ct)));

        Assert.Equal([null, Refusal.UnknownProjectTemplate], outcomes.Order());
    }

    [Fact]
    public async Task An_agent_deletes_no_project_template_and_restores_nothing_even_for_an_admin()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(Postgres);
        long team = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Lead));
        IProjectTemplateService templates = workspace.Server.Api<IProjectTemplateService>(lead.Browser);
        long kept = await templates.CreateTemplateAsync(new NewProjectTemplateForm { Name = "Kept", TeamId = team }, Ct);
        long deleted = await templates.CreateTemplateAsync(new NewProjectTemplateForm { Name = "Deleted", TeamId = team }, Ct);
        await templates.DeleteTemplateAsync(deleted, Ct);
        await using McpClient ofLead = await workspace.Server.Agents.OpenMcpAsync((await workspace.Server.Agents.ConnectAsync(lead.Browser)).AccessToken);
        await using McpClient ofAdmin = await workspace.Server.Agents.OpenMcpAsync((await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser)).AccessToken);

        await ofLead.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, ("test_delete_project_template", new Dictionary<string, object?> { ["templateId"] = kept }));
        await ofAdmin.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, ("test_restore_deleted_item", new Dictionary<string, object?> { ["kind"] = nameof(DeletedKind.ProjectTemplate), ["id"] = deleted }));

        Assert.Equal("Kept", (await templates.GetTemplateAsync(kept, Ct)).Name);
        Assert.Contains(await workspace.Server.Api<IDeletionService>(workspace.Admin.Browser).GetDeletedAsync(Ct), item => item.Kind == DeletedKind.ProjectTemplate && item.Id == deleted);
    }

    private static DeletedItemForm Deleted(DeletedKind kind, long id) => new() { Kind = kind, Id = id };

    private IProjectTemplateService ProjectTemplates(TestWorkspace.Member member) => Workspace.Server.Api<IProjectTemplateService>(member.Browser);

    private Task<long> CreateProjectTemplateAsync() => ProjectTemplates(Mona).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = Cast.ArtId }, Ct);

    private Task<long> AddToProjectTemplateAsync(long projectTemplateId, string name) =>
        Templates.Of(Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectTemplateId = projectTemplateId, Name = name }, Ct);

    /// <summary>Has Mona put a file on the first task of the template.</summary>
    private async Task AddFileAsync(long templateId)
    {
        long file = await Templates.UploadAsync((templateId, "hero.png"));
        TaskTemplateForm form = await Templates.FormAsync(Mona, templateId);
        form.Tasks[0].Files = [new TemplateFile("hero.png", file)];
        await Templates.Of(Mona).ChangeTemplateAsync(form, Ct);
    }

    private Task RestoreAsync(DeletedKind kind, long id) => Deletions.RestoreAsync(Deleted(kind, id), Ct);

    private async Task PurgeExpiredAsync()
    {
        await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);
    }

    /// <summary>The ids of the Task templates the database still holds, deleted ones included.</summary>
    private async Task<IReadOnlyList<long>> StoredAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.TaskTemplates.IgnoreQueryFilters().OrderBy(template => template.Id).Select(template => template.Id).ToListAsync(Ct);
    }
}
