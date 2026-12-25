using Hasana.Application.ProjectTemplates;
using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of what project templates carry share: a template of Art with the roles Designer and Crew, on a server that runs every background worker, and the team Air with Huda.</summary>
public abstract class ProjectTemplatePartsTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    private protected FormCast Forms { get; private set; } = null!;

    private protected TestWorkspace.Member Huda { get; private set; } = null!;

    private protected long AirId { get; private set; }

    /// <summary>The template, with the section Build, the Dropdown field Risk of Low and High, the Tag Urgent and the two roles.</summary>
    private protected ProjectTemplateDetail Template { get; private set; } = null!;

    private protected long DesignerId => Template.Roles[0].Id!.Value;

    private protected long CrewId => Template.Roles[1].Id!.Value;

    private protected long BuildId => Template.Sections[0].Id!.Value;

    private protected IProjectOverviewService Overviews => Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser);

    public async ValueTask InitializeAsync()
    {
        (Cast, Rules) = await RuleCast.StartWithWorkersAsync(postgres);
        Forms = new FormCast(Cast);
        AirId = await Cast.Workspace.CreateTeamAsync("Air");
        Huda = await Cast.Workspace.AddPersonToAsync("Huda Karim", (AirId, TeamRole.Lead));
        long id = await Templates(Cast.Mona).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = Cast.ArtId }, Ct);
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(id, Ct));
        form.Sections = [new TemplateSectionAnswer(null, "Build")];
        form.Fields = [new Application.ProjectTemplates.TemplateFieldForm { Name = "Risk", Kind = CustomFieldKind.Dropdown, OptionNames = ["Low", "High"] }];
        form.Tags = [new TemplateTagAnswer(null, "Urgent")];
        form.Roles = [new TemplateRoleAnswer(null, "Designer"), new TemplateRoleAnswer(null, " Crew ")];
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);
        Template = await Templates(Cast.Mona).GetTemplateAsync(id, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Cast.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private protected static RuleForm RuleOf((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) => new() { Name = rule.Name, Trigger = rule.Trigger, Actions = [.. actions] };

    private protected static TemplateRoleFill With(long roleId, TestWorkspace.Member person) => new(roleId, person.Id);

    private protected IProjectTemplateService Templates(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IProjectTemplateService>(member.Browser);

    private protected IProjectTemplatePartService Parts(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IProjectTemplatePartService>(member.Browser);

    private protected ITaskTemplateService TaskTemplates(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ITaskTemplateService>(member.Browser);

    /// <summary>Has Mona make a Rule in the template.</summary>
    private protected async Task<long> AddRuleAsync((string Name, RuleTriggerForm Trigger) rule, params RuleActionForm[] actions) =>
        (await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = RuleOf(rule, actions) }, Ct)).Id;

    /// <summary>Has Mona make a Task template in the template, with its answers changed as <paramref name="change" /> does.</summary>
    private protected async Task AddTaskTemplateAsync(string name, Action<TaskTemplateForm>? change = null)
    {
        long id = await TaskTemplates(Cast.Mona).CreateTemplateAsync(new NewTaskTemplateForm { ProjectTemplateId = Template.Id, Name = name }, Ct);
        TaskTemplateForm form = TaskTemplateForm.From(await TaskTemplates(Cast.Mona).GetTemplateAsync(id, Ct));
        change?.Invoke(form);
        await TaskTemplates(Cast.Mona).ChangeTemplateAsync(form, Ct);
    }

    /// <summary>Has Mona make a project of Art from the template with the roles filled so.</summary>
    private protected Task<ProjectFromTemplate> UseAsync(params TemplateRoleFill[] fills) => UseAsync(Cast.Mona, FormFor(Cast.Mona, fills));

    private protected Task<ProjectFromTemplate> UseAsync(TestWorkspace.Member member, ProjectFromTemplateForm form) => Templates(member).CreateProjectAsync(form, Ct);

    private protected ProjectFromTemplateForm FormFor(TestWorkspace.Member owner, params TemplateRoleFill[] fills) =>
        new() { TemplateId = Template.Id, Name = "Autumn", TeamId = Cast.ArtId, OwnerId = owner.Id, Roles = fills };

    private protected async Task<IEnumerable<(string Name, string Label)>> RolesOfAsync(long projectId) =>
        (await Overviews.GetOverviewAsync(projectId, Ct)).Roles.Select(role => (role.Person.Name, role.Label));

    private protected async Task<IReadOnlyList<RuleView>> RulesOfAsync(long projectId) => (await Rules.Of(Cast.Mona).GetRulesAsync(projectId, Ct)).Rules;

    /// <summary>The project's own sections, Custom field and options as Mona reads them.</summary>
    private protected async Task<(long BuildId, CustomFieldSummary Risk)> SetupOfAsync(long projectId)
    {
        ProjectDetail project = await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = projectId }, Ct);
        return (project.Sections.Single(section => section.Name == "Build").Id!.Value, Assert.Single(await Cast.Mona.Fields.GetProjectFieldsAsync(projectId, Ct)));
    }
}
