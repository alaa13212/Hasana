using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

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
        await omar.AcceptAsync(parent, omar.Id);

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

    [Fact]
    public async Task A_history_comes_in_pages_of_twenty_that_together_hold_every_entry_once_newest_first()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await SeedAsync(id, Enumerable.Range(0, 40).Select(index => new TaskActivity { Kind = ActivityKind.Renamed, From = "Sketch", To = $"Sketch {index}", At = HasanaServer.START.AddMinutes(1 + index / 15) }));

        ActivityPage<ActivityView> first = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All });
        ActivityPage<ActivityView> second = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All, Before = ActivityPlace.Of(first.Items[^1]) });
        ActivityPage<ActivityView> last = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All, Before = ActivityPlace.Of(second.Items[^1]) });

        Assert.Equal([(20, true), (20, true), (1, false)], new[] { first, second, last }.Select(page => (page.Items.Count, page.HasMore)));
        ActivityView[] all = [.. first.Items, .. second.Items, .. last.Items];
        Assert.Equal([.. Enumerable.Range(0, 40).Reverse().Select(index => $"Sketch {index}"), null], all.Select(entry => entry.To));
        Assert.Equal(41, all.Select(entry => entry.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(ActivityTarget.Project)]
    [InlineData(ActivityTarget.CustomField)]
    [InlineData(ActivityTarget.Tag)]
    public async Task What_a_reader_may_not_see_makes_no_page_shorter_and_never_says_that_there_is_more(ActivityTarget hidden)
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = secretTask, Name = _urgent }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        (ActivityKind kind, long targetId) = hidden switch
        {
            ActivityTarget.Project => (ActivityKind.HomeAdded, secret),
            ActivityTarget.CustomField => (ActivityKind.FieldSet, await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Size" }, Ct)),
            _ => (ActivityKind.TagAdded, (await _mona.Tags.GetProjectTagsAsync(secret, Ct)).Single().Id),
        };
        TaskActivity Hidden(int index) => new() { Kind = kind, TargetId = targetId, From = "Size", To = "Reorganisation", At = HasanaServer.START.AddMinutes(index) };
        await SeedAsync(id, Enumerable.Range(0, 30).Select(index => Hidden(-60 + index)));
        await SeedAsync(id, Enumerable.Range(0, 38).Select(index => index % 2 == 0 ? new TaskActivity { Kind = ActivityKind.Renamed, From = "Sketch", To = $"Sketch {index}", At = HasanaServer.START.AddMinutes(1 + index) } : Hidden(1 + index)));

        ActivityPage<ActivityView> page = await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetActivityAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All }, Ct);
        LatestTaskActivity<ActivityView> latest = await _workspace.Server.Api<ITaskActivityService>(omar.Browser).GetLatestActivityAsync(id, Ct);

        Assert.Equal((20, false), (page.Items.Count, page.HasMore));
        Assert.Equal(19, page.Items.Count(entry => entry.Kind == ActivityKind.Renamed));
        Assert.Equal((20, false), (latest.All.Items.Count, latest.All.HasMore));
        Assert.DoesNotContain(page.Items, entry => entry.Kind == kind);
    }

    [Fact]
    public async Task A_page_that_is_to_reach_back_to_a_time_does_so_in_one_answer_up_to_a_limit()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await SeedAsync(id, Enumerable.Range(0, 260).Select(index => new TaskActivity { Kind = ActivityKind.Renamed, From = "Sketch", To = $"Sketch {index}", At = HasanaServer.START.AddMinutes(1 + index) }));
        ActivityPlace newest = ActivityPlace.Of((await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All })).Items[0]);

        ActivityPage<ActivityView> near = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All, BackTo = newest.At.AddMinutes(-5) });
        ActivityPage<ActivityView> reached = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All, Before = newest, BackTo = newest.At.AddMinutes(-50) });
        ActivityPage<ActivityView> cut = await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.All, Before = newest, BackTo = HasanaServer.START });

        Assert.Equal([(20, true), (50, true), (ActivityQuery.LONGEST_PAGE_SIZE, true)], new[] { near, reached, cut }.Select(page => (page.Items.Count, page.HasMore)));
        Assert.Equal([newest.At.AddMinutes(-1), newest.At.AddMinutes(-50)], [reached.Items[0].At, reached.Items[^1].At]);
    }

    [Fact]
    public async Task Each_part_of_the_feed_finds_its_changes_however_many_others_came_since()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await SeedAsync(id, Enumerable.Range(0, 3).Select(index => new TaskActivity { Kind = index == 0 ? ActivityKind.ReviewChanged : ActivityKind.StatusChanged, From = nameof(WorkStatus.ToDo), To = index == 1 ? nameof(WorkStatus.InProgress) : nameof(WorkStatus.InReview), At = HasanaServer.START.AddMinutes(1 + index) }));
        await SeedAsync(id, Enumerable.Range(0, 25).Select(index => new TaskActivity { Kind = ActivityKind.Renamed, From = "Sketch", To = $"Sketch {index}", At = HasanaServer.START.AddMinutes(10 + index) }));

        LatestTaskActivity<ActivityView> latest = await _activity.GetLatestActivityAsync(id, Ct);

        Assert.Equal([(ActivityKind.StatusChanged, nameof(WorkStatus.InProgress)), (ActivityKind.Created, null)], latest.BetweenComments.Items.Select(entry => (entry.Kind, entry.To)));
        Assert.Equal([ActivityKind.ReviewChanged], latest.Reviews.Items.Select(entry => entry.Kind));
        Assert.Equal((false, false, true), (latest.BetweenComments.HasMore, latest.Reviews.HasMore, latest.All.HasMore));
        Assert.Equal(latest.BetweenComments.Items.Select(entry => entry.Id), (await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.Comments })).Items.Select(entry => entry.Id));
        Assert.Equal([ActivityKind.Created], (await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.Comments, Before = ActivityPlace.Of(latest.BetweenComments.Items[0]) })).Items.Select(entry => entry.Kind));
        Assert.Empty((await ReadAsync(new TaskActivityQuery { ItemId = id, Mode = FeedMode.Reviews, Before = ActivityPlace.Of(latest.Reviews.Items[0]) })).Items);
    }

    [Fact]
    public async Task What_agents_did_is_listed_however_many_later_entries_the_reader_may_not_see()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await SeedAsync(id, Enumerable.Range(0, 101).Select(index => new TaskActivity
        {
            ActorKind = ActorKind.Agent,
            Kind = index == 0 ? ActivityKind.Renamed : ActivityKind.HomeAdded,
            TargetId = index == 0 ? null : TestWorkspace.UNKNOWN_ID,
            From = "Sketch",
            To = "Reorganisation",
            At = HasanaServer.START.AddMinutes(index),
        }));

        Assert.Equal(ActivityKind.Renamed, Assert.Single((await _activity.GetByAgentsAsync(new AgentActivityQuery(), Ct)).Items).Change?.Kind);
    }

    [Fact]
    public async Task What_agents_did_is_read_to_its_end_page_by_page_with_nothing_twice_or_left_out()
    {
        long id = await _mona.QuickAddAsync(_project, "Sketch");
        await SeedAsync(id, Enumerable.Range(0, 70).Select(index => new TaskActivity { ActorKind = ActorKind.Agent, Kind = ActivityKind.Renamed, From = "Sketch", To = $"Task {index}", At = HasanaServer.START.AddMinutes(index / 7) }));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.ProjectActivities.AddRange(Enumerable.Range(0, 60).Select(index => new ProjectActivity
            {
                ProjectId = _project,
                ActorId = _mona.Id,
                ActorKind = ActorKind.Agent,
                Kind = ProjectActivityKind.Renamed,
                FromLabelOrName = "Brand",
                ToLabelOrName = $"Project {index}",
                At = HasanaServer.START.AddMinutes(index / 6),
            }));
            await db.SaveChangesAsync(Ct);
        }

        List<AgentActionView> read = [];
        List<int> sizes = [];
        ActivityPage<AgentActionView> page;
        do
        {
            page = await _activity.GetByAgentsAsync(new AgentActivityQuery { Before = read.Count == 0 ? null : AgentActionCursor.Of(read[^1]) }, Ct);
            read.AddRange(page.Items);
            sizes.Add(page.Items.Count);
        }
        while (page.HasMore);

        Assert.Equal([50, 50, 30], sizes);
        Assert.Equal(130, read.Select(action => action.Change?.To ?? action.ProjectChange!.ToLabelOrName).Distinct().Count());
        Assert.Equal(read.Select(action => action.At).OrderDescending(), read.Select(action => action.At));
    }

    private async Task<IReadOnlyList<ActivityKind>> KindsAsync(long taskId) =>
        (await _activity.GetActivityAsync(taskId, Ct)).Select(entry => entry.Kind).ToList();

    private Task<ActivityPage<ActivityView>> ReadAsync(TaskActivityQuery query) => _activity.GetActivityAsync(query, Ct);

    /// <summary>Adds <paramref name="entries" /> by Mona to the task's history, one after the other.</summary>
    private async Task SeedAsync(long taskId, IEnumerable<TaskActivity> entries)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        foreach (TaskActivity entry in entries)
        {
            (entry.TaskId, entry.ActorId) = (taskId, _mona.Id);
            db.TaskActivities.Add(entry);
            await db.SaveChangesAsync(Ct);
        }
    }
}
