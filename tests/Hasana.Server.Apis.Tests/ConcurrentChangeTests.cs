using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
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
                OutcomeAsync(_mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _project }, Ct)),
                OutcomeAsync(_omar.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = other }, Ct)));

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
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION refuse_removal() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''refused''; END';
            CREATE TRIGGER refuse_removal BEFORE DELETE ON task_homes FOR EACH ROW EXECUTE FUNCTION refuse_removal();
            """, Ct);

        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = _project }, Ct));

            Assert.Equal(_project, (await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse_removal CASCADE", Ct);
        }
    }

    [Fact]
    public async Task Editing_a_tag_as_it_leaves_the_project_is_refused()
    {
        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Urgent" }, Ct);
        ProjectTagView tag = Assert.Single(await _mona.Tags.GetProjectTagsAsync(_project, Ct));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction removal = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR NO KEY UPDATE", Ct);
        await db.ProjectTags.Where(listing => listing.ProjectId == _project).ExecuteDeleteAsync(Ct);

        Task edit = _omar.Tags.EditTagAsync(new EditTagForm { TagId = tag.Id, Name = "Later", Colour = tag.Colour }, Ct);
        await Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, Ct);
        await removal.CommitAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => edit);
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
            long project = await _mona.CreateProjectAsync($"Secret {race}", (_art, ProjectVisibility.Private));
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
    public async Task A_description_saved_over_one_the_person_has_not_seen_is_refused_until_they_have_seen_it()
    {
        await _omar.DescribeAsync(_task, "Front and side");
        TaskDescriptionForm form = new() { TaskId = _task, Description = "From above" };

        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChanged, () => _mona.Tasks.DescribeTaskAsync(form, Ct));
        form.PreviousDescription = "Front and side";
        await _mona.Tasks.DescribeTaskAsync(form, Ct);

        Assert.Equal("From above", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Fact]
    public async Task Of_two_descriptions_saved_at_once_one_is_refused()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");

            Refusal?[] outcomes = await Task.WhenAll(
                OutcomeAsync(_mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = task, Description = "Mona" }, Ct)),
                OutcomeAsync(_omar.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = task, Description = "Omar" }, Ct)));

            Assert.Equal([null, Refusal.DescriptionChanged], outcomes.Order());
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

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(taskId, Ct);
}
