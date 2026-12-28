using Hasana.Application.Activity;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Selection that is moved between sections and projects, and its shared Custom fields.</summary>
public sealed class SelectionPlaceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _sketch;
    private long _ink;
    private long _paint;
    private long _review;

    private TestWorkspace.Member Mona => _cast.Mona;

    private ISelectionService Selections => Of(Mona);

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _review = await new RuleCast(_cast).AddSectionAsync("Review");
        _sketch = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch");
        _ink = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Ink");
        _paint = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Paint");
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Tasks_moved_to_a_section_go_to_its_end_in_the_order_named_and_those_in_it_stay()
    {
        await MoveAsync(new SelectionMoveForm { TaskIds = [_ink], SectionId = _review });

        await MoveAsync(new SelectionMoveForm { TaskIds = [_paint, _ink, _sketch], SectionId = _review });

        Assert.Equal([_ink, _paint, _sketch], await InSectionAsync(_review));
    }

    [Fact]
    public async Task Tasks_dropped_beside_another_land_there_in_the_order_named()
    {
        long frame = await Mona.QuickAddAsync(_cast.ProjectId, "Frame");
        long sand = await Mona.QuickAddAsync(_cast.ProjectId, "Sand");
        await MoveAsync(new SelectionMoveForm { TaskIds = [frame, sand, _ink], SectionId = _review });

        await MoveAsync(new SelectionMoveForm { TaskIds = [_paint, _ink], SectionId = _review, IsDropped = true, NeighbourId = sand });
        Assert.Equal([frame, _paint, _ink, sand], await InSectionAsync(_review));

        await MoveAsync(new SelectionMoveForm { TaskIds = [frame, _paint], SectionId = _review, IsDropped = true, NeighbourId = sand, IsAfterNeighbour = true });
        Assert.Equal([_ink, sand, frame, _paint], await InSectionAsync(_review));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => MoveAsync(new SelectionMoveForm { TaskIds = [_ink], SectionId = TestWorkspace.UNKNOWN_ID }));
    }

    [Fact]
    public async Task A_task_shown_only_through_its_parent_is_neither_moved_nor_removed_and_stops_all()
    {
        long line = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _sketch, Name = "Line" }, Ct);
        BlockingTask[] blocking = [new(line, "Line", Refusal.InheritsProject)];

        Assert.Equal(blocking, (await RefusedAsync(() => MoveAsync(new SelectionMoveForm { TaskIds = [_ink, line], SectionId = _review }))).Tasks);

        Assert.Empty(await InSectionAsync(_review));
        SelectionProject standing = Assert.Single((await Selections.GetStandingAsync([_ink, line], Ct)).Projects);
        Assert.Equal(_cast.ProjectId, standing.ProjectId);
        Assert.Equal(blocking, standing.BlockingMove);
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.TaskNeedsAHome), .. blocking], standing.BlockingRemove);
    }

    [Fact]
    public async Task Tasks_are_added_to_a_project_together_and_removed_from_it_together()
    {
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        await Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _ink, ProjectId = ideas }, Ct);

        await Selections.AddToProjectAsync(new SelectionHomeForm { TaskIds = [_sketch, _ink, _paint], ProjectId = ideas }, Ct);
        Assert.Equal(new[] { _sketch, _ink, _paint }.Order(), (await ListedAsync(ideas)).Order());

        await Selections.RemoveFromProjectAsync(new SelectionProjectForm { TaskIds = [_sketch, _ink], ProjectId = ideas }, Ct);
        Assert.Equal([_paint], await ListedAsync(ideas));

        SelectionRefusedException refused = await RefusedAsync(() => Selections.RemoveFromProjectAsync(new SelectionProjectForm { TaskIds = [_paint, _ink], ProjectId = _cast.ProjectId }, Ct));
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.TaskNeedsAHome)], refused.Tasks);
        Assert.Equal([_sketch, _ink, _paint], await ListedAsync(_cast.ProjectId));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Selections.AddToProjectAsync(new SelectionHomeForm { TaskIds = [_ink], ProjectId = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_subtask_selected_with_a_task_above_it_is_added_only_through_that_one(bool isParentFirst)
    {
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long line = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _sketch, Name = "Line" }, Ct);
        long dash = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = line, Name = "Dash" }, Ct);

        await Selections.AddToProjectAsync(new SelectionHomeForm { TaskIds = isParentFirst ? [_sketch, dash, _ink] : [dash, _sketch, _ink], ProjectId = ideas }, Ct);

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal([_sketch, _ink], await db.TaskHomes.Where(home => home.ProjectId == ideas).OrderBy(home => home.Position).Select(home => home.TaskId).ToListAsync(Ct));
        await Selections.AddToProjectAsync(new SelectionHomeForm { TaskIds = [line], ProjectId = ideas }, Ct);
        Assert.False(await db.TaskHomes.AnyAsync(home => home.TaskId == line, Ct));
    }

    [Fact]
    public async Task Tasks_that_move_from_several_sections_leave_no_gap_and_get_one_entry_each()
    {
        long frame = await Mona.QuickAddAsync(_cast.ProjectId, "Frame");
        long sand = await Mona.QuickAddAsync(_cast.ProjectId, "Sand");
        await MoveAsync(new SelectionMoveForm { TaskIds = [frame, sand], SectionId = _review });

        await MoveAsync(new SelectionMoveForm { TaskIds = [sand, _sketch], SectionId = _review, IsDropped = true, NeighbourId = frame });

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        List<(long, long?, int)> homes = (await db.TaskHomes.Where(home => home.ProjectId == _cast.ProjectId).OrderBy(home => home.SectionId).ThenBy(home => home.Position).ToListAsync(Ct))
            .Select(home => (home.TaskId, home.SectionId, home.Position)).ToList();
        Assert.Equal([(sand, _review, 1), (_sketch, _review, 2), (frame, _review, 3), (_ink, null, 1), (_paint, null, 2)], homes);
        ActivityView entry = Assert.Single(await _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(_sketch, Ct), item => item.Kind == ActivityKind.HomeMoved);
        Assert.Equal(("Spring release", "Review"), (entry.From, entry.To));
    }

    [Fact]
    public async Task Who_does_not_work_on_the_project_moves_nothing_in_it()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => Of(_cast.Omar).MoveAsync(new SelectionMoveForm { TaskIds = [_ink], ProjectId = _cast.ProjectId, SectionId = _review }, Ct));

        SelectionStanding standing = await Of(_cast.Omar).GetStandingAsync([_ink], Ct);
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.ProjectChangeNotAllowed)], Assert.Single(standing.Projects).BlockingMove);
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.ProjectChangeNotAllowed)], standing.BlockingOf(SelectionAction.AddToProject));
    }

    [Fact]
    public async Task Tasks_go_to_a_section_of_ones_own_on_My_Tasks_in_the_order_named()
    {
        long later = await My(Mona).AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);
        long frame = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Frame");
        await MoveMineAsync(new SelectionMyTasksMoveForm { TaskIds = [frame], SectionId = later });

        await MoveMineAsync(new SelectionMyTasksMoveForm { TaskIds = [_paint, frame, _sketch], SectionId = later });
        Assert.Equal([_paint, _sketch, frame], await MineAsync(later));
        Assert.Equal([_ink], await MineAsync(null));

        await MoveMineAsync(new SelectionMyTasksMoveForm { TaskIds = [_ink, frame], SectionId = later, IsDropped = true, BeforeTaskId = _sketch });
        Assert.Equal([_paint, _ink, frame, _sketch], await MineAsync(later));

        await _cast.Sami.AssignAsync(_paint, _cast.Sami.Id);
        Assert.Equal([new BlockingTask(_paint, "Paint", Refusal.NotOnMyTasks)],
            (await RefusedAsync(() => MoveMineAsync(new SelectionMyTasksMoveForm { TaskIds = [_ink, _paint] }))).Tasks);
        Assert.Equal([_ink, frame, _sketch], await MineAsync(later));
    }

    [Fact]
    public async Task A_field_of_a_project_that_lists_every_task_is_set_on_all_and_no_other_is_offered()
    {
        long size = await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Number }, Ct);
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = ideas, Name = "Mood" }, Ct);
        await Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _ink, ProjectId = ideas }, Ct);
        long villain = await Mona.QuickAddAsync(ideas, "Villain");

        SelectionField offered = Assert.Single((await Selections.GetStandingAsync([_sketch, _ink], Ct)).Fields);
        Assert.Equal(("Spring release", "Size", size), (offered.ProjectName, offered.Field.Name, offered.Field.Id));
        Assert.Empty((await Selections.GetStandingAsync([_sketch, villain], Ct)).Fields);

        await Selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [_sketch, _ink], FieldId = size, Number = 3 }, Ct);
        Assert.Equal([3, 3], await SizesAsync(_sketch, _ink));

        SelectionRefusedException refused = await RefusedAsync(() => Selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [_sketch, villain], FieldId = size, Number = 5 }, Ct));
        Assert.Equal((villain, "Villain"), (Assert.Single(refused.Tasks).TaskId, refused.Tasks[0].Name));
        await Selections.SetFieldValueAsync(new SelectionFieldForm { TaskIds = [_sketch], FieldId = size }, Ct);
        Assert.Equal([null, 3], await SizesAsync(_sketch, _ink));
    }

    private static Task<SelectionRefusedException> RefusedAsync(Func<Task> call) => Assert.ThrowsAsync<SelectionRefusedException>(call);

    private ISelectionService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ISelectionService>(member.Browser);

    private IMyWorkService My(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IMyWorkService>(member.Browser);

    private Task MoveAsync(SelectionMoveForm form)
    {
        form.ProjectId = _cast.ProjectId;
        return Selections.MoveAsync(form, Ct);
    }

    /// <summary>Moves tasks on Mona's My Tasks a minute later than what came before.</summary>
    private Task MoveMineAsync(SelectionMyTasksMoveForm form)
    {
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        return Selections.MoveMyTasksAsync(form, Ct);
    }

    private async Task<long[]> InSectionAsync(long sectionId) =>
        (await ReadAsync(_cast.ProjectId)).Sections.Single(section => section.Id == sectionId).Tasks.Select(task => task.Id).ToArray();

    private async Task<long[]> ListedAsync(long projectId) => (await ReadAsync(projectId)).Sections.SelectMany(section => section.Tasks).Select(task => task.Id).ToArray();

    private Task<ProjectDetail> ReadAsync(long projectId) => Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = projectId, Filter = TaskFilter.All }, Ct);

    private async Task<long[]> MineAsync(long? sectionId) =>
        (await My(Mona).GetMyTasksAsync(new MyTasksQuery(), Ct)).Groups.Single(group => group.SectionId == sectionId).YourMove.Select(row => row.Task.Id).ToArray();

    private async Task<decimal?[]> SizesAsync(params long[] taskIds)
    {
        List<decimal?> sizes = [];
        foreach (long taskId in taskIds)
            sizes.Add((await Mona.Tasks.GetTaskAsync(taskId, Ct)).Fields.SingleOrDefault(field => field.Name == "Size")?.Number);

        return sizes.ToArray();
    }
}
