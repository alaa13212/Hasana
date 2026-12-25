using Hasana.Application.Attachments;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Tasks;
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
    public async Task<long> UseAsync(TestWorkspace.Member member, long id) => (await MakeAsync(member, id)).TaskId;

    /// <summary>As <see cref="UseAsync" />; answers the task with what was left out.</summary>
    public Task<TaskFromTemplate> MakeAsync(TestWorkspace.Member member, long id) => Of(member).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = "Autumn launch" }, Ct);

    /// <summary>Has the member save the template once <paramref name="change" /> changed its tasks, to which the subtask Write and Draft below it are added the first time; a changed description of a saved task saves by itself, as on the page.</summary>
    public async Task SaveAsync((TestWorkspace.Member Member, long Id) saving, Action<List<TemplateTaskForm>> change)
    {
        TaskTemplateForm form = await FormAsync(saving.Member, saving.Id);
        if (form.Tasks.Count == 1)
            form.Tasks.AddRange([new TemplateTaskForm { Key = -1, Depth = 1, Name = "Write" }, new TemplateTaskForm { Key = -2, Depth = 2, Name = "Draft" }]);

        Dictionary<long, string> before = form.Tasks.Where(task => task.Key > 0).ToDictionary(task => task.Key, task => task.Description);
        change(form.Tasks);
        await Of(saving.Member).ChangeTemplateAsync(form, Ct);
        foreach (TemplateTaskForm task in form.Tasks.Where(task => before.TryGetValue(task.Key, out string? was) && was != task.Description))
            await Of(saving.Member).DescribeTaskAsync(new TemplateTaskDescriptionForm { TemplateId = saving.Id, TemplateTaskId = task.Key, Description = task.Description }, Ct);
    }

    /// <summary>Has <paramref name="member" />, or Mona, upload a file for the template, which no save put on it yet; answers its id.</summary>
    public Task<long> UploadAsync((long TemplateId, string Name) file, TestWorkspace.Member? member = null) =>
        new AttachmentCalls(cast.Workspace, member ?? cast.Mona).UploadAsync(new AttachmentPlace { TaskTemplateId = file.TemplateId }, file.Name);

    /// <summary>Has Mona add a Number field to a project; answers its id.</summary>
    public Task<long> AddFieldAsync(long projectId, string name) =>
        cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = projectId, Name = name, Kind = CustomFieldKind.Number }, Ct);

    /// <summary>Has Mona add a tag to a project's list; answers its id.</summary>
    public async Task<long> AddTagAsync(long projectId, string name)
    {
        await cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = projectId, Name = name }, Ct);
        return (await cast.Mona.Tags.GetProjectTagsAsync(projectId, Ct)).Single(tag => tag.Name == name).Id;
    }
}
