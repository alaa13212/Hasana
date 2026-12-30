using Hasana.Application.Projects;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Selection asks of the database.</summary>
public sealed class SelectionQueryTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The tables of what the tasks of a Selection have in common.</summary>
    private static readonly string[] SHARED_TABLES = ["people", "teams", "sections", "custom_fields"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _print;
    private long _project;

    private ISelectionService Selections => _workspace.Server.Api<ISelectionService>(_mona.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await _queries.StartWorkspaceAsync(postgres);
        _print = await _workspace.CreateTeamAsync("Print");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_print, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _print);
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
    public async Task Each_further_task_adds_only_the_read_of_itself_and_of_its_pause_and_the_record_of_its_Undo_to_a_status()
    {
        (int one, int many) = await CountAsync(taskIds => Selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [.. taskIds], Status = WorkStatus.InProgress }, Ct));

        Assert.Equal(one + 2 * 3, many);
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("reopen")]
    [InlineData("decline")]
    public async Task Closing_the_offer_of_many_tasks_sends_as_many_statements_as_that_of_two(string change)
    {
        long rigging = await _workspace.CreateTeamAsync("Rigging");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (rigging, TeamRole.Lead));
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_print, TeamRole.Member));
        TestWorkspace.Member maker = change == "decline" ? lina : _mona;
        ISelectionService selections = _workspace.Server.Api<ISelectionService>(maker.Browser);
        await CountAsync(2);

        int two = await CountAsync(2);
        int several = await CountAsync(6);

        Assert.True(two > 0);
        Assert.Equal(two, several);

        async Task<int> CountAsync(int count)
        {
            long[] taskIds = await AddTasksAsync(count);
            foreach (long taskId in taskIds)
                await ReadyAsync(taskId);

            SelectionStatusResult changed = change switch
            {
                "decline" => await selections.DeclineAsync(new SelectionDeclineForm { TaskIds = [.. taskIds], Reason = "Not this season", IsNoticeHeld = true }, Ct),
                _ => await selections.SetStatusAsync(new SelectionStatusForm { TaskIds = [.. taskIds], Status = change == "complete" ? WorkStatus.Done : WorkStatus.ToDo, IsNoticeHeld = true }, Ct),
            };
            Assert.Equal(count, changed.UndoTokens.Count);
            return (await _queries.StatementsOfAsync(() => maker.Undo.CloseEachAsync(changed.UndoTokens, Ct))).Count;
        }

        async Task ReadyAsync(long taskId)
        {
            if (change == "decline")
                await _mona.AssignTeamAsync(taskId, rigging);
            else if (change == "reopen")
                await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done }, Ct);
            else
            {
                long waiting = await sara.QuickAddOwnAsync(_project, "Ink");
                await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = waiting, OtherTaskId = taskId, Direction = DependencyDirection.BlockedBy }, Ct);
            }
        }
    }

    [Fact]
    public async Task Moving_many_tasks_reads_as_often_as_moving_one()
    {
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Review" }, Ct);

        await AssertReadsAlikeAsync(taskIds => Selections.MoveAsync(new SelectionMoveForm { TaskIds = [.. taskIds], ProjectId = _project, SectionId = review }, Ct));
        await AssertReadsAlikeAsync(taskIds => Selections.MoveAsync(new SelectionMoveForm { TaskIds = [.. taskIds], ProjectId = _project, SectionId = review, IsDropped = true }, Ct));
    }

    [Fact]
    public async Task Dating_many_tasks_and_giving_the_reason_read_as_often_as_for_one()
    {
        DateUpdate due = new(DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().Date.AddDays(7)));
        Dictionary<int, SelectionDatesResult> changed = [];
        await AssertReadsAlikeAsync(async taskIds => changed[taskIds.Length] = await Selections.ChangeDatesAsync(new SelectionDatesForm { TaskIds = [.. taskIds], Due = due }, Ct), AssignMineAsync);

        int one = await _queries.OfAsync(() => GiveReasonAsync(changed[1]));
        Assert.Equal(one, await _queries.OfAsync(() => GiveReasonAsync(changed[3])));

        Task GiveReasonAsync(SelectionDatesResult result) => _mona.Dates.GiveDateChangeReasonAsync(new DateChangeReasonForm { UndoToken = result.UndoToken!.Value, ReasonText = "Scope grew" }, Ct);
    }

    [Theory]
    [InlineData("assign")]
    [InlineData("claim")]
    [InlineData("hand off")]
    [InlineData("requested date")]
    [InlineData("field")]
    [InlineData("add to project")]
    [InlineData("remove from project")]
    public async Task Who_acts_and_what_is_chosen_are_read_as_often_for_many_tasks_as_for_two(string change)
    {
        long art = (await _mona.Projects.GetActiveProjectsAsync(Ct)).Single(project => project.Id == _project).TeamId;
        long rigging = await _workspace.CreateTeamAsync("Rigging");
        await _workspace.AllowClaimingAsync(art);
        long ideas = await _mona.CreateProjectAsync("Ideas", art);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Number }, Ct);
        Func<long[], Task> call = change switch
        {
            "assign" => taskIds => Selections.AssignAsync(new SelectionAssignmentForm { TaskIds = [.. taskIds], PersonId = _mona.Id }, Ct),
            "claim" => taskIds => Selections.ClaimAsync(new SelectionClaimForm { TaskIds = [.. taskIds] }, Ct),
            "hand off" => taskIds => Selections.HandOffAsync(new SelectionTeamForm { TaskIds = [.. taskIds], TeamId = rigging }, Ct),
            "requested date" => taskIds => Selections.SetRequestedDateAsync(new SelectionRequestedDateForm { TaskIds = [.. taskIds], Date = new DateOnly(2030, 1, 1) }, Ct),
            "field" => taskIds => Selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [.. taskIds], FieldId = size, Number = 3 }, Ct),
            "add to project" => taskIds => Selections.AddToProjectAsync(new SelectionHomeForm { TaskIds = [.. taskIds], ProjectId = ideas }, Ct),
            _ => taskIds => Selections.RemoveFromProjectAsync(new SelectionProjectForm { TaskIds = [.. taskIds], ProjectId = ideas }, Ct),
        };

        long[] two = await AddTasksAsync(2);
        long[] several = await AddTasksAsync(5);
        await ReadyAsync([.. two, .. several]);
        await _queries.OfAsync(() => call(two));
        int[] ofTwo = SHARED_TABLES.Select(_queries.OfTable).ToArray();
        await _queries.OfAsync(() => call(several));

        Assert.True(ofTwo.Sum() > 0);
        Assert.Equal(ofTwo, SHARED_TABLES.Select(_queries.OfTable));

        async Task ReadyAsync(long[] taskIds)
        {
            foreach (long taskId in taskIds)
            {
                if (change == "claim")
                    await _mona.AssignTeamAsync(taskId, art);
                else if (change == "hand off")
                    await _mona.AssignAsync(taskId, _mona.Id);
                else if (change == "remove from project")
                    await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = ideas }, Ct);
            }
        }
    }

    private async Task AssignMineAsync(long[] taskIds)
    {
        foreach (long taskId in taskIds)
            await _mona.AssignAsync(taskId, _mona.Id);
    }

    private async Task AssertReadsAlikeAsync(Func<long[], Task> call, Func<long[], Task>? ready = null)
    {
        (int one, int many) = await CountAsync(call, ready);

        Assert.True(one > 0);
        Assert.Equal(one, many);
    }

    /// <summary>
    ///     How many queries <paramref name="call" /> sends for one new task and for three, each first readied by <paramref name="ready" />, after a first call that fills the
    ///     caches.
    /// </summary>
    private async Task<(int One, int Many)> CountAsync(Func<long[], Task> call, Func<long[], Task>? ready = null)
    {
        long[] first = await AddTasksAsync(3);
        long[] single = await AddTasksAsync(1);
        long[] several = await AddTasksAsync(3);
        if (ready is not null)
            await ready([.. first, .. single, .. several]);

        await call(first);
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
