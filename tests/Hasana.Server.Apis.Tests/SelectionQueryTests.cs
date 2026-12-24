using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Selection asks of the database.</summary>
public sealed class SelectionQueryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _project;

    private ISelectionService Selections => _workspace.Server.Api<ISelectionService>(_mona.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await _queries.StartWorkspaceAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Print");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public ValueTask DisposeAsync() => _workspace.DisposeAsync();

    [Fact]
    public async Task The_standing_of_many_tasks_reads_as_often_as_that_of_one() =>
        await AssertReadsAlikeAsync(taskIds => Selections.GetStandingAsync(taskIds, Ct));

    [Fact]
    public async Task Following_many_tasks_and_stopping_read_as_often_as_for_one()
    {
        await AssertReadsAlikeAsync(taskIds => Selections.StopFollowingAsync(taskIds, Ct));
        await AssertReadsAlikeAsync(async taskIds =>
        {
            await Selections.StopFollowingAsync(taskIds, Ct);
            await Selections.FollowAsync(taskIds, Ct);
        });
    }

    [Fact]
    public async Task Tagging_many_tasks_and_taking_the_tag_off_read_as_often_as_for_one()
    {
        long tagged = await _mona.QuickAddAsync(_project, "Cover");
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = tagged, Name = "Hero" }, Ct);
        long tagId = Assert.Single((await Selections.GetStandingAsync([tagged], Ct)).Tags).Tag.Id;

        await AssertReadsAlikeAsync(taskIds => Selections.AddTagAsync(new SelectionTagForm { TaskIds = [.. taskIds], TagId = tagId }, Ct));
        await AssertReadsAlikeAsync(async taskIds =>
        {
            await Selections.AddTagAsync(new SelectionTagForm { TaskIds = [.. taskIds], TagId = tagId }, Ct);
            await Selections.RemoveTagAsync(new SelectionTagForm { TaskIds = [.. taskIds], TagId = tagId }, Ct);
        });
    }

    [Fact]
    public async Task Each_further_task_adds_only_the_read_of_itself_and_of_its_pause_to_a_status()
    {
        (int one, int many) = await CountAsync(taskIds => Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [.. taskIds], Status = WorkStatus.InProgress }, Ct));

        Assert.Equal(one + 2 * 2, many);
    }

    private async Task AssertReadsAlikeAsync(Func<long[], Task> call)
    {
        (int one, int many) = await CountAsync(call);

        Assert.True(one > 0);
        Assert.Equal(one, many);
    }

    /// <summary>How many queries <paramref name="call" /> sends for one new task and for three, after a first call that fills the caches.</summary>
    private async Task<(int One, int Many)> CountAsync(Func<long[], Task> call)
    {
        await call(await AddTasksAsync(3));
        long[] single = await AddTasksAsync(1);
        long[] several = await AddTasksAsync(3);
        return (await _queries.OfAsync(() => call(single)), await _queries.OfAsync(() => call(several)));
    }

    private async Task<long[]> AddTasksAsync(int count)
    {
        long[] taskIds = new long[count];
        for (int index = 0; index < count; index++)
            taskIds[index] = await _mona.QuickAddAsync(_project, "Sketch");

        return taskIds;
    }
}
