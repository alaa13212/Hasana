using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What making a task with many subtasks from a Task template asks of the database.</summary>
public sealed class TaskFromTemplateQueryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();

    private TestWorkspace _workspace = null!;

    public async ValueTask InitializeAsync() => _workspace = await TestWorkspace.StartAsync(postgres, builder =>
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_queries)));
    });

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_template_with_many_subtasks_reads_as_often_as_one_with_few_and_does_as_much_for_each()
    {
        long art = await _workspace.CreateTeamAsync("Print");
        long air = await _workspace.CreateTeamAsync("Radio");
        TestWorkspace.Member mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member sami = await _workspace.AddPersonToAsync("Sami Nasser", (art, TeamRole.Member));
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (air, TeamRole.Lead));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long project = await mona.CreateProjectAsync("Spring release", art);
        long second = await mona.CreateProjectAsync("Second", art);
        long points = await mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = "Points", Kind = CustomFieldKind.Number }, Ct);
        await mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = project, Name = "Hurry" }, Ct);
        long urgent = (await mona.Tags.GetProjectTagsAsync(project, Ct)).Single().Id;
        long brief = await mona.QuickAddAsync(project, "The brief");
        ITaskTemplateService templates = _workspace.Server.Api<ITaskTemplateService>(mona.Browser);
        long small = await CreateAsync(1);
        long large = await CreateAsync(20);
        await UseAsync(small);

        int few = await _queries.OfAsync(() => UseAsync(small));
        int told = await _workspace.ToldAsync(sami, NoticeKind.Assigned);
        int many = await _queries.OfAsync(() => UseAsync(large));

        Assert.Equal(few, many);
        Assert.Equal((2, 22), (told, await _workspace.ToldAsync(sami, NoticeKind.Assigned)));
        Assert.Equal((22, 44), (await _workspace.ToldAsync(huda, NoticeKind.LandedInIntake), await _workspace.ToldAsync(omar, NoticeKind.MentionedYou)));
        Assert.Equal(44, (await mona.Tasks.GetTaskAsync(brief, Ct)).RelatedTasks!.Items.Count);

        Task UseAsync(long id) => templates.CreateTaskAsync(new TaskFromTemplateForm { TemplateId = id, Name = "Autumn launch" }, Ct);

        async Task<long> CreateAsync(int subtasks)
        {
            string mentioning = $"[him]({new MentionLink(MentionKind.Person, omar.Id).ToAddress()}) [it]({new MentionLink(MentionKind.Task, brief).ToAddress()})";
            long id = await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = project, Name = $"With {subtasks}" }, Ct);
            TaskTemplateForm form = TaskTemplateForm.From(await templates.GetTemplateAsync(id, Ct));
            for (int number = 1; number <= subtasks; number++)
            {
                form.Tasks.Add(new TemplateTaskForm
                {
                    Key = -number,
                    Depth = 1,
                    Name = "Hold parts",
                    Fields = [new TemplateFieldForm { FieldId = points, Number = number }],
                    TagIds = [urgent],
                    FollowerIds = [omar.Id],
                    ProjectIds = [second],
                    Files = [new TemplateFile("Guide", Url: "https://guide.example/")],
                    BlockedBy = number == 1 ? [] : [new TemplateTaskDependency(1 - number, DependencyType.FinishToStart)],
                });
                form.Tasks.Add(new TemplateTaskForm { Name = "Write", Depth = 1, Description = mentioning, Assignee = TemplateAssignee.Person(sami.Id, art) });
                form.Tasks.Add(new TemplateTaskForm { Name = "Air", Depth = 1, Description = mentioning, Assignee = TemplateAssignee.Team(air) });
            }

            await templates.ChangeTemplateAsync(form, Ct);
            return id;
        }
    }
}
