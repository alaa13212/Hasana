using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Hasana.Domain.Visibility;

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
    private readonly string _urgent = $"Urgent-{postgres.NextUniqueId()}";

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
        await _mona.RenameAsync(id, "Sketch the hero");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _mona.DescribeAsync(id, "Front and side");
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

        await _mona.RenameAsync(id, " Sketch ");
        await _mona.DescribeAsync(id, string.Empty);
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
        Assert.Equal((ActivityKind.SubtaskAdded, "Outline", subtask), (added.Kind, added.To, added.OpenTargetId));
    }

    [Fact]
    public async Task Moving_a_subtask_records_who_reordered_it_and_when_and_a_move_that_changes_nothing_records_nothing()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long outline = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Outline" }, Ct);
        long draft = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = id, Name = "Draft" }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));

        await _huda.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = draft, NeighbourId = outline }, Ct);
        await _huda.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = draft, NeighbourId = outline }, Ct);

        ActivityView moved = (await _activity.GetActivityAsync(id, Ct))[0];
        Assert.Equal((ActivityKind.SubtaskMoved, "Draft", _huda.Id, HasanaServer.START.AddMinutes(5)), (moved.Kind, moved.To, moved.Actor.Id, moved.At));
        Assert.Equal(1, (await _activity.GetActivityAsync(id, Ct)).Count(entry => entry.Kind == ActivityKind.SubtaskMoved));
        Assert.Equal([ActivityKind.Created], await KindsAsync(outline));
    }

    [Fact]
    public async Task Setting_and_clearing_a_custom_field_value_records_the_field_and_the_value_and_a_repeat_records_nothing()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Notes" }, Ct);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        long large = (await _mona.Fields.GetProjectFieldsAsync(_project, Ct)).Single(field => field.Id == size).Options.Single(option => option.Name == "Large").Id;

        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = id, FieldId = notes, Text = "Mind the hands" }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = id, FieldId = notes, Text = "Mind the hands" }, Ct);
        await _huda.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = id, FieldId = size, OptionId = large }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = id, FieldId = notes }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = id, FieldId = notes }, Ct);

        IReadOnlyList<ActivityView> history = await _activity.GetActivityAsync(id, Ct);

        Assert.Equal(
            [(ActivityKind.FieldCleared, "Notes", null), (ActivityKind.FieldSet, "Size", "Large"), (ActivityKind.FieldSet, "Notes", "Mind the hands"), (ActivityKind.Created, null, null)],
            history.Select(entry => (entry.Kind, entry.From, entry.To)));
        Assert.Equal(["Mona Al-Saud", "Huda Nasser", "Mona Al-Saud", "Mona Al-Saud"], history.Select(entry => entry.Actor.Name));
    }

    [Fact]
    public async Task Adding_and_removing_a_tag_is_recorded_and_tagging_twice_or_removing_a_tag_that_is_not_on_the_task_records_nothing()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        NewTaskTagForm urgent = new() { TaskId = id, Name = _urgent };
        await _mona.Tags.AddNewTagAsync(urgent, Ct);
        await _mona.Tags.AddNewTagAsync(urgent, Ct);
        long tag = (await _mona.Tags.GetProjectTagsAsync(_project, Ct)).Single().Id;

        await _huda.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = id, TagId = tag }, Ct);
        await _huda.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = id, TagId = tag }, Ct);

        IReadOnlyList<ActivityView> history = await _activity.GetActivityAsync(id, Ct);
        Assert.Equal([(ActivityKind.TagRemoved, _urgent, null), (ActivityKind.TagAdded, null, _urgent), (ActivityKind.Created, null, null)], history.Select(entry => (entry.Kind, entry.From, entry.To)));
        Assert.Equal("Huda Nasser", history[0].Actor.Name);
    }

    [Fact]
    public async Task Adding_a_task_to_a_project_and_taking_it_out_are_recorded_with_the_projects_name()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long ideas = await _mona.CreateBacklogAsync("Ideas", _art);

        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = id, ProjectId = ideas }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = id, ProjectId = ideas }, Ct);
        await _huda.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = id, ProjectId = ideas }, Ct);

        IReadOnlyList<ActivityView> history = await _activity.GetActivityAsync(id, Ct);
        Assert.Equal([(ActivityKind.HomeRemoved, "Ideas", null), (ActivityKind.HomeAdded, null, "Ideas"), (ActivityKind.Created, null, null)], history.Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task Moving_a_task_between_sections_or_positions_is_recorded_and_a_move_that_changes_nothing_records_nothing()
    {
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Review" }, Ct);
        long first = await _mona.QuickAddAsync(_project, "Sketch");
        long second = await _mona.QuickAddAsync(_project, "Outline");
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = first, ProjectId = _project, NeighbourId = second }, Ct);
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = second, ProjectId = _project }, Ct);

        await _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = first, ProjectId = _project, NeighbourId = second, IsAfterNeighbour = true }, Ct);
        await _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = first, ProjectId = _project, SectionId = review }, Ct);
        await _huda.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = first, ProjectId = _project }, Ct);

        IReadOnlyList<ActivityView> history = await _activity.GetActivityAsync(first, Ct);
        Assert.Equal(
            [(ActivityKind.HomeMoved, "Spring release", null), (ActivityKind.HomeMoved, "Spring release", "Review"), (ActivityKind.HomeMoved, "Spring release", null), (ActivityKind.Created, null, null)],
            history.Select(entry => (entry.Kind, entry.From, entry.To)));
        Assert.Equal([ActivityKind.Created], await KindsAsync(second));
    }

    [Fact]
    public async Task A_task_home_in_a_project_a_reader_may_not_read_is_left_out_of_the_activity_they_see()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = id, ProjectId = secret }, Ct);

        IReadOnlyList<ActivityView> asOutsider = await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(id, Ct);

        Assert.Equal([ActivityKind.HomeAdded, ActivityKind.Created], await KindsAsync(id));
        Assert.Equal([ActivityKind.Created], asOutsider.Select(entry => entry.Kind));
    }

    [Fact]
    public async Task A_person_who_reads_a_task_only_through_a_second_project_sees_its_activity()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = secretTask, ProjectId = _project }, Ct);
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = secretTask, OpenedFromProjectId = _project, Name = _urgent }, Ct);

        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(secretTask, Ct);

        Assert.Equal([ActivityKind.TagAdded, ActivityKind.HomeAdded, ActivityKind.Created], history.Select(entry => entry.Kind));
    }

    [Fact]
    public async Task Activity_is_unknown_to_anyone_who_cannot_read_the_task()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long id = await _mona.QuickAddAsync(secret, "Merge teams");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(id, Ct));
    }

    [Fact]
    public async Task A_reader_of_a_private_parent_task_sees_its_subtask_activity()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long parent = await _mona.QuickAddAsync(secret, "Sketch");
        long section = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = parent, Name = "Inking" }, Ct);
        long first = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Outline" }, Ct);
        long second = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Draft" }, Ct);
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = second, NeighbourId = first }, Ct);
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = second, SectionId = section }, Ct);
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (engineering, TeamRole.Lead));
        await _mona.AssignTeamAsync(parent, engineering);
        await omar.AssignAsync(parent, omar.Id);

        IReadOnlyList<ActivityKind> seen = (await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(parent, Ct))
            .Select(entry => entry.Kind).ToList();

        Assert.Contains(ActivityKind.SubtaskAdded, seen);
        Assert.Contains(ActivityKind.SubtaskMoved, seen);
        Assert.Contains(ActivityKind.SubtaskSectioned, seen);
    }

    [Fact]
    public async Task An_unmapped_activity_kind_fails_rather_than_passing_through()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TaskActivities.Add(new TaskActivity
            {
                TaskId = id,
                ActorId = _mona.Id,
                At = HasanaServer.START,
                Kind = (ActivityKind)999,
            });
            await db.SaveChangesAsync(Ct);
        }

        await Assert.ThrowsAsync<RemoteServiceException>(() => _activity.GetActivityAsync(id, Ct));
    }

    private async Task<IReadOnlyList<ActivityKind>> KindsAsync(long taskId) =>
        (await _activity.GetActivityAsync(taskId, Ct)).Select(entry => entry.Kind).ToList();
}
