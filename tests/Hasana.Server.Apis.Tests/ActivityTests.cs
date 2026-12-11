using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class ActivityTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private ITaskActivityService _activity = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _activity = _workspace.Server.Api<ITaskActivityService>(_mona.Browser);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_new_task_records_who_created_it_and_when()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));

        long id = await _mona.QuickAddAsync(_project, "Sketch");

        ActivityView entry = Assert.Single(await _activity.GetActivityAsync(id, Ct));
        Assert.Equal((ActivityKind.Created, _mona.Id, HasanaServer.START.AddHours(2)), (entry.Kind, entry.Actor.Id, entry.At));
        Assert.Equal("Mona Al-Saud", entry.Actor.Name);
    }

    [Fact]
    public async Task Renaming_editing_the_description_and_changing_the_status_are_recorded_newest_first_with_who_made_them()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.Tasks.EditTaskAsync(new TaskEditForm { TaskId = id, Name = "Sketch the hero", Description = string.Empty }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.Tasks.EditTaskAsync(new TaskEditForm { TaskId = id, Name = "Sketch the hero", Description = "Front and side" }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = WorkStatus.InProgress }, Ct);

        IReadOnlyList<ActivityView> history = await _activity.GetActivityAsync(id, Ct);

        Assert.Equal(
            [
                (ActivityKind.StatusChanged, "ToDo", "InProgress"),
                (ActivityKind.DescriptionChanged, null, null),
                (ActivityKind.Renamed, "Sketch", "Sketch the hero"),
                (ActivityKind.Created, null, null),
            ],
            history.Select(entry => (entry.Kind, entry.From, entry.To)));
        Assert.Equal(["Huda Nasser", "Mona Al-Saud", "Mona Al-Saud", "Mona Al-Saud"], history.Select(entry => entry.Actor.Name));
        Assert.Equal(HasanaServer.START.AddMinutes(3), history[0].At);
    }

    [Fact]
    public async Task A_save_that_changes_nothing_and_a_repeated_status_record_nothing()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");

        await _mona.Tasks.EditTaskAsync(new TaskEditForm { TaskId = id, Name = " Sketch ", Description = string.Empty }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = id, Status = WorkStatus.ToDo }, Ct);

        Assert.Equal([ActivityKind.Created], await KindsAsync(id));
    }

    [Fact]
    public async Task Assigning_a_task_records_the_person_it_went_to()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");

        await _mona.AssignAsync(id, _huda.Id);

        ActivityView entry = (await _activity.GetActivityAsync(id, Ct))[0];
        Assert.Equal((ActivityKind.Assigned, "Huda Nasser"), (entry.Kind, entry.Target!.Name));
    }

    [Fact]
    public async Task A_subtask_records_its_creation_and_its_parent_records_the_subtask_added()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");

        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Outline" }, Ct);

        Assert.Equal([ActivityKind.Created], await KindsAsync(subtask));
        ActivityView added = (await _activity.GetActivityAsync(id, Ct))[0];
        Assert.Equal((ActivityKind.SubtaskAdded, "Outline"), (added.Kind, added.To));
    }

    [Fact]
    public async Task Moving_a_subtask_records_who_reordered_it_and_when_and_a_move_that_changes_nothing_records_nothing()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long outline = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Outline" }, Ct);
        long draft = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Draft" }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));

        await _huda.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = draft, Places = -1 }, Ct);
        await _huda.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = draft, Places = -1 }, Ct);

        ActivityView moved = (await _activity.GetActivityAsync(id, Ct))[0];
        Assert.Equal((ActivityKind.SubtaskMoved, "Draft", _huda.Id, HasanaServer.START.AddMinutes(5)), (moved.Kind, moved.To, moved.Actor.Id, moved.At));
        Assert.Equal(1, (await _activity.GetActivityAsync(id, Ct)).Count(entry => entry.Kind == ActivityKind.SubtaskMoved));
        Assert.Equal([ActivityKind.Created], await KindsAsync(outline));
    }

    [Fact]
    public async Task Activity_is_unknown_to_anyone_who_cannot_read_the_task()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ProjectVisibility.Private));
        long id = await _mona.QuickAddAsync(secret, "Merge teams");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(id, Ct));
    }

    private async Task<IReadOnlyList<ActivityKind>> KindsAsync(long taskId) =>
        (await _activity.GetActivityAsync(taskId, Ct)).Select(entry => entry.Kind).ToList();
}
