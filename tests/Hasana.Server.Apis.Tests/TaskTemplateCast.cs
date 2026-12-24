using Hasana.Application.TaskTemplates;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the tests of Task templates do again and again with <paramref name="cast" />.</summary>
internal sealed class TaskTemplateCast(ArtTeamCast cast)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Adds the team Air with its two people.</summary>
    public async Task<AirTeam> AddAirAsync()
    {
        long air = await cast.Workspace.CreateTeamAsync("Air");
        TestWorkspace.Member huda = await cast.Workspace.AddPersonToAsync("Huda Karim", (air, TeamRole.Lead));
        return new AirTeam(air, huda, await cast.Workspace.AddPersonToAsync("Rami Saleh", (air, TeamRole.Member)));
    }

    /// <summary>The Task templates as <paramref name="member" /> calls them.</summary>
    public ITaskTemplateService Of(TestWorkspace.Member member) => cast.Workspace.Server.Api<ITaskTemplateService>(member.Browser);

    /// <summary>Has Mona make a template with <paramref name="name" /> in the cast's project.</summary>
    public Task<long> CreateAsync(string name) => CreateAsync(cast.Mona, name);

    /// <summary>Has <paramref name="member" /> make a template with <paramref name="name" /> in the cast's project.</summary>
    public Task<long> CreateAsync(TestWorkspace.Member member, string name) => Of(member).CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = cast.ProjectId, Name = name }, Ct);

    /// <summary>Has Mona make a template of the task <paramref name="tasks" /> starts with and the subtasks after it.</summary>
    public async Task<long> CreateOfAsync(params TemplateTaskForm[] tasks)
    {
        long id = await CreateAsync("Launch");
        TaskTemplateForm form = await FormAsync(cast.Mona, id);
        form.Tasks = tasks.ToList();
        await Of(cast.Mona).ChangeTemplateAsync(form, Ct);
        return id;
    }

    /// <summary>The answers that keep the template as <paramref name="member" /> reads it.</summary>
    public async Task<TaskTemplateForm> FormAsync(TestWorkspace.Member member, long id) => TaskTemplateForm.From(await Of(member).GetTemplateAsync(id, Ct));

    /// <summary>Has <paramref name="member" /> make the task "Autumn launch" from the template, in no section; answers its id.</summary>
    public Task<long> UseAsync(TestWorkspace.Member member, long id) => Of(member).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = "Autumn launch" }, Ct);
}
