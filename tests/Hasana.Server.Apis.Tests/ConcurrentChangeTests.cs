using Hasana.Application.RichText;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Changes to one task or project made at the same time.</summary>
public sealed class ConcurrentChangeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        (Team art, Person mona, Person omar) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            return (
                artTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Omar Haddad", (artTeam, TeamRole.Member)));
        });
        _art = art.Id;
        _mona = _workspace.MemberFor(mona);
        _omar = _workspace.MemberFor(omar);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Two_people_removing_a_tasks_last_two_projects_at_once_leave_it_in_one()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");
            await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = other }, Ct);

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _project }, Ct)),
                TestWorkspace.OutcomeAsync(() => _omar.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = other }, Ct)));

            Assert.Equal([null, Refusal.TaskNeedsAHome], outcomes.Order());
            TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
            TaskHomeView left = Assert.Single(detail.Homes);
            Assert.Equal(left.ProjectId, detail.ProjectId);
        }
    }

    [Fact]
    public async Task A_removal_that_fails_leaves_the_owning_project_as_it_was()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = other }, Ct);
        using FailingWrites failing = FailingWrites.Of(_workspace.Server, "DELETE FROM task_homes");

        await Assert.ThrowsAnyAsync<Exception>(() => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = _project }, Ct));

        Assert.Equal(_project, (await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId);
    }

    [Fact]
    public async Task Two_people_filling_the_same_empty_field_at_once_both_succeed_and_the_history_shows_both()
    {
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");

            await Task.WhenAll(
                _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = "Mona" }, Ct),
                _omar.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = "Omar" }, Ct));

            IReadOnlyList<ActivityView> history = await HistoryAsync(task);
            string[] set = history.Where(entry => entry.Kind == ActivityKind.FieldSet).Select(entry => entry.To!).ToArray();
            Assert.Equal(["Mona", "Omar"], set.Order());
            TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
            Assert.Equal(set[0], Assert.Single(detail.Fields).Text);
        }
    }

    [Fact]
    public async Task Following_a_task_twice_at_once_succeeds_both_times()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");

            await Task.WhenAll(_omar.Followers.FollowTaskAsync(task, Ct), _omar.Followers.FollowTaskAsync(task, Ct));

            Assert.Single((await _mona.Tasks.GetTaskAsync(task, Ct)).Followers);
        }
    }

    [Fact]
    public async Task Adding_a_project_member_twice_at_once_succeeds_both_times()
    {
        for (int race = 0; race < RACES; race++)
        {
            long project = await _mona.CreateProjectAsync($"Secret {race}", (_art, ItemVisibility.Private));
            ProjectMemberForm form = new() { ProjectId = project, PersonId = _omar.Id };

            await Task.WhenAll(_mona.Projects.AddMemberAsync(form, Ct), _omar.Projects.AddMemberAsync(form, Ct));

            Assert.Single(await _mona.Projects.GetMembersAsync(project, Ct));
        }
    }

    [Fact]
    public async Task Moving_and_listing_custom_fields_at_once_leaves_them_in_one_order()
    {
        List<long> fields = new();
        foreach (string name in (string[])["One", "Two", "Three", "Four"])
            fields.Add(await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = name, Kind = CustomFieldKind.Text }, Ct));

        for (int race = 0; race < RACES; race++)
        {
            await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = fields[3], IsListed = false }, Ct);

            await Task.WhenAll(
                _mona.Fields.MoveCustomFieldAsync(new MoveCustomFieldForm { FieldId = fields[0], Places = 1 }, Ct),
                _omar.Fields.MoveCustomFieldAsync(new MoveCustomFieldForm { FieldId = fields[2], Places = -2 }, Ct),
                _omar.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = fields[3], IsListed = true }, Ct));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            int[] positions = db.CustomFields.Where(field => field.ProjectId == _project).OrderBy(field => field.Position).Select(field => field.Position).ToArray();
            Assert.Equal([1, 2, 3, 4], positions);
        }
    }

    [Fact]
    public async Task A_rename_keeps_a_description_saved_in_between_and_the_history_names_each_person()
    {
        await _omar.DescribeAsync(_task, "Front and side");

        await _mona.RenameAsync(_task, "Sketch the villain");

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("Sketch the villain", "Front and side"), (detail.Name, detail.Description));
        Assert.Equal(
            [(ActivityKind.Renamed, "Mona Al-Saud"), (ActivityKind.DescriptionChanged, "Omar Haddad"), (ActivityKind.Created, "Mona Al-Saud")],
            (await HistoryAsync(_task)).Select(entry => (entry.Kind, entry.Actor.Name)));
    }

    [Fact]
    public async Task The_last_of_two_descriptions_wins_and_the_other_text_stays_in_the_history()
    {
        await _omar.DescribeAsync(_task, "Front and side");
        SavedDescription saved = await _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = "From above" }, Ct);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal(("From above", saved.Description, saved.DescriptionHtml, saved.Version), (detail.Description, detail.Description, detail.DescriptionHtml, detail.DescriptionVersion));
        ActivityView latest = (await HistoryAsync(_task))[0];
        DescriptionDiff diff = await _workspace.Server.Api<ITaskActivityService>(_omar.Browser).GetDescriptionChangesAsync(_task, latest.RevisionId!.Value, Ct);
        Assert.Contains("Front and side", string.Concat(diff.Lines.SelectMany(line => line.Parts).Where(part => part.Kind != DiffKind.Added).Select(part => part.Text)));
    }

    [Fact]
    public async Task An_editors_older_save_that_arrives_late_changes_nothing_and_answers_what_stands()
    {
        Guid editor = Guid.NewGuid();
        await SaveAsync("From above and below", 2);
        SavedDescription late = await SaveAsync("From above", 1);
        SavedDescription next = await SaveAsync("From", 3);

        Assert.Equal(("From above and below", next.Version - 1), (late.Description, late.Version));
        Assert.Equal("From", (await _omar.Tasks.GetTaskAsync(_task, Ct)).Description);

        Task<SavedDescription> SaveAsync(string text, int number) => _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = text, Turn = new SaveTurn { EditorId = editor, Number = number } }, Ct);
    }

    [Fact]
    public async Task What_is_added_to_a_description_as_someone_saves_it_loses_nothing()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");
            await _mona.DescribeAsync(task, "Front");

            await Task.WhenAll(AddAsync("one"), AddAsync("two"), AddAsync("three"));

            Assert.Equal(["Front", "one", "three", "two"], (await _mona.Tasks.GetTaskAsync(task, Ct)).Description.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));

            Task AddAsync(string word) => _omar.Tasks.AddToTaskDescriptionAsync(new TaskDescriptionAdditionForm { TaskId = task, Markdown = word }, Ct);
        }
    }

    [Fact]
    public async Task Of_two_descriptions_saved_at_once_one_stands_and_both_are_kept()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");

            await Task.WhenAll(_mona.DescribeAsync(task, "Mona"), _omar.DescribeAsync(task, "Omar"));

            TaskDetail detail = await _mona.Tasks.GetTaskAsync(task, Ct);
            Assert.Equal(2, detail.DescriptionVersion);
            Assert.Contains(detail.Description, new[] { "Mona", "Omar" });
            Assert.Equal(2, (await HistoryAsync(task)).Count(entry => entry.Kind == ActivityKind.DescriptionChanged));
        }
    }

    [Fact]
    public async Task Moving_and_adding_subtasks_at_once_leaves_them_in_one_order()
    {
        for (int race = 0; race < RACES; race++)
        {
            long parent = await _mona.QuickAddAsync(_project, $"Task {race}");
            List<long> subtasks = new();
            foreach (string name in (string[])["One", "Two", "Three", "Four"])
                subtasks.Add(await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = name }, Ct));

            await Task.WhenAll(
                _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtasks[3], NeighbourId = subtasks[0] }, Ct),
                _omar.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtasks[2], NeighbourId = subtasks[0] }, Ct),
                _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Five" }, Ct));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            int[] positions = db.Tasks.Where(task => task.ParentId == parent).OrderBy(task => task.Position).Select(task => task.Position).ToArray();
            Assert.Equal([1, 2, 3, 4, 5], positions);
        }
    }

    [Fact]
    public async Task Moving_adding_and_removing_tasks_in_a_project_at_once_leaves_them_in_one_order()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        for (int race = 0; race < RACES; race++)
        {
            long project = await _mona.CreateProjectAsync($"Board {race}", _art);
            List<long> tasks = new();
            foreach (string name in (string[])["One", "Two", "Three", "Four"])
                tasks.Add(await _mona.QuickAddAsync(project, name));

            await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = tasks[1], ProjectId = other }, Ct);
            long joining = await _mona.QuickAddAsync(other, "Joining");

            await Task.WhenAll(
                _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = tasks[3], ProjectId = project, NeighbourId = tasks[0] }, Ct),
                _omar.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = tasks[2], ProjectId = project, NeighbourId = tasks[0] }, Ct),
                _omar.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = tasks[1], ProjectId = project }, Ct),
                _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = joining, ProjectId = project }, Ct),
                _omar.QuickAddAsync(project, "Five"));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            int[] positions = db.TaskHomes.Where(home => home.ProjectId == project).OrderBy(home => home.Position).Select(home => home.Position).ToArray();
            Assert.Equal([1, 2, 3, 4, 5], positions);
        }
    }

    [Fact]
    public async Task An_empty_comment_on_a_task_the_writer_cannot_read_is_refused_as_empty()
    {
        long hidden = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private)), "Plan");
        ICommentService comments = _workspace.Server.Api<ICommentService>((await _workspace.AddPersonAsync("Lina Haddad")).Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => comments.AddCommentAsync(new NewCommentForm { TaskId = hidden, Body = "Hi" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => comments.AddCommentAsync(new NewCommentForm { TaskId = hidden }, Ct));
    }

    [Fact]
    public async Task A_comment_restored_as_it_is_purged_is_either_back_or_gone()
    {
        long update = await PostStatusUpdateAsync();
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);
        for (int race = 0; race < RACES; race++)
        {
            long comment = await StatusUpdateComments(_omar).AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"Race {race}" }, Ct);
            await StatusUpdateComments(_omar).DeleteCommentAsync(comment, Ct);

            Refusal?[] outcomes = await Task.WhenAll(
                OutcomeAsync(StatusUpdateComments(_omar).RestoreCommentAsync(comment, Ct)),
                OutcomeAsync(deletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.StatusUpdateComment, Id = comment }, Ct)));

            IReadOnlyList<CommentView> left = (await StatusUpdateComments(_omar).GetCommentsAsync([update], Ct))[update];
            Assert.True(outcomes switch
            {
                [Refusal.UnknownComment, null] => left.All(item => item.Id != comment),
                [null, Refusal.UnknownDeletedItem] => left.Any(item => item.Id == comment && !item.IsDeleted),
                _ => false,
            }, $"Race {race}: {string.Join(", ", outcomes)}");
        }
    }

    private static async Task<Refusal?> OutcomeAsync(Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    private Task<long> PostStatusUpdateAsync() =>
        _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private IStatusUpdateCommentService StatusUpdateComments(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateCommentService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(taskId, Ct);
}
