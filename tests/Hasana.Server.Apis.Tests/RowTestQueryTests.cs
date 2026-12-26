using System.Text.RegularExpressions;
using Hasana.Application.Attachments;
using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whether the queries behind a task or a project test the rows they show, rather than list every task of the workspace that would pass.</summary>
public sealed partial class RowTestQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    private TestWorkspace.Member _mona = null!;
    private long _project;
    private long _task;

    [Fact]
    public async Task Whether_a_file_is_on_a_readable_task_is_asked_of_its_own_task()
    {
        await SeedAsync();
        long file = await new AttachmentCalls(Workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");

        AttachmentRun run = null!;
        await Queries.OfAsync(async () => run = await Workspace.Server.Api<IAttachmentService>(_mona.Browser).GetRunAsync(file, Ct));

        Assert.Equal([file], run.Files.Select(item => item.Id));
        Assert.Equal(2, Queries.OfTable("attachments"));
        Assert.Equal(0, Queries.OfPattern(ListedFileTasks()));
    }

    [Fact]
    public async Task Whether_a_task_is_late_is_asked_of_the_task_itself()
    {
        await SeedAsync();
        IProjectService projects = Workspace.Server.Api<IProjectService>(_mona.Browser);
        ProjectQuery late = new() { ProjectId = _project, Where = ReadyFilters.Of(ReadyFilter.Late) };

        await AssertTestsRowsAsync(() => projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct));
        await AssertTestsRowsAsync(() => projects.GetProjectAsync(late, Ct));
        await AssertTestsRowsAsync(() => Workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_project, Ct));
        await AssertTestsRowsAsync(() => Workspace.Server.Api<IWidgetNumbersService>(_mona.Browser).GetTeamsAsync(new WidgetTeamsQuery(), Ct));
    }

    /// <summary>A query that lists the readable tasks to look the task of a file up in.</summary>
    [GeneratedRegex(@"\.task_id IN \(\s*SELECT \w+\.id\s+FROM tasks AS")]
    private static partial Regex ListedFileTasks();

    /// <summary>A query that lists the late tasks of the workspace to look a task up in.</summary>
    [GeneratedRegex(@"\(\s*SELECT (1|\w+\.id)\s+FROM tasks AS (\w+)\s+WHERE \2\.deleted_at IS NULL AND \2\.closed_at IS NULL AND \2\.due_date IS NOT NULL")]
    private static partial Regex ListedLateTasks();

    private async Task AssertTestsRowsAsync(Func<Task> read)
    {
        await Queries.OfAsync(read);

        Assert.NotEqual(0, Queries.OfText(".due_date < @"));
        Assert.Equal(0, Queries.OfPattern(ListedLateTasks()));
    }

    private async Task SeedAsync()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        _mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
        long design = await Workspace.Server.Api<IProjectService>(_mona.Browser).AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Design" }, Ct);
        _task = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = design, Name = "Sketch the hero" });
    }
}
