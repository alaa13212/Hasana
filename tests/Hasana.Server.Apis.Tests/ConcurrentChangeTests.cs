using Hasana.Application.RichText;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Changes to one task or project made at the same time.</summary>
public sealed class ConcurrentChangeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NO_DEADLOCK_CHECK = "SET LOCAL deadlock_timeout = '1h'";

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
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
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
    public async Task A_subtask_added_under_a_subtask_as_its_task_changes_project_follows_it()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = other }, Ct);
        long middle = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Ink" }, Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE task_ancestors IN SHARE MODE", Ct);

        Task<long> add = _omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = middle, Name = "Shade" }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        Task removal = _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = _project }, Ct);
        await Task.WhenAny(removal, _workspace.WaitForBlockedAsync(2));
        await stall.CommitAsync(Ct);
        long added = await add;
        await removal;

        Assert.Equal(other, (await _mona.Tasks.GetTaskAsync(added, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_role_given_while_its_team_moves_away_from_the_persons_lead_never_stays()
    {
        long studio = await _workspace.CreateTeamAsync("Studio");
        long ink = await _workspace.CreateTeamAsync("Ink", studio);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Farouk", (studio, TeamRole.Lead));
        TestWorkspace.Member nora = await _workspace.AddPersonToAsync("Nora Aziz", (ink, TeamRole.Member));
        long secret = await nora.CreateProjectAsync("Secret", (ink, ItemVisibility.Private));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE project_roles IN SHARE MODE", Ct);

        Task give = _workspace.Server.Api<IProjectRoleService>(nora.Browser).SetRoleAsync(new ProjectRoleForm { ProjectId = secret, PersonId = lina.Id, Label = "Sponsor" }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        Task move = _workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = ink, ParentId = null }, Ct);
        await Task.WhenAny(move, _workspace.WaitForBlockedAsync(2));
        await stall.CommitAsync(Ct);
        await give;
        await move;

        Assert.Empty((await _workspace.Server.Api<IProjectOverviewService>(nora.Browser).GetOverviewAsync(secret, Ct)).Roles);
    }

    [Fact]
    public async Task A_team_move_that_drops_a_role_as_it_is_removed_still_moves_the_team()
    {
        long studio = await _workspace.CreateTeamAsync("Studio");
        long ink = await _workspace.CreateTeamAsync("Ink", studio);
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Farouk", (studio, TeamRole.Lead));
        TestWorkspace.Member nora = await _workspace.AddPersonToAsync("Nora Aziz", (ink, TeamRole.Member));
        long secret = await nora.CreateProjectAsync("Secret", (ink, ItemVisibility.Private));
        await _workspace.Server.Api<IProjectRoleService>(nora.Browser).SetRoleAsync(new ProjectRoleForm { ProjectId = secret, PersonId = lina.Id, Label = "Sponsor" }, Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction removal = await db.Database.BeginTransactionAsync(Ct);
        await db.ProjectRoles.IgnoreQueryFilters().Where(role => role.ProjectId == secret).ExecuteDeleteAsync(Ct);

        Task move = _workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = ink, ParentId = null }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        await removal.CommitAsync(Ct);
        await move;

        TeamList teams = await _workspace.Admin.Teams.GetTeamsAsync(Ct);
        Assert.Null(teams.Teams.Single(team => team.Id == ink).ParentId);
    }

    [Fact]
    public async Task A_change_that_deadlocks_as_it_takes_its_rows_is_made_again()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction rival = await BeginRivalAsync(db);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR UPDATE", Ct);

        Task move = _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = _task, ProjectId = _project }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR UPDATE", Ct);
        await rival.CommitAsync(Ct);

        await move;
    }

    [Fact]
    public async Task A_change_that_deadlocks_in_a_bulk_change_is_made_again()
    {
        ProjectMemberForm form = new() { ProjectId = _project, PersonId = _omar.Id };
        await _mona.Projects.AddMemberAsync(form, Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction rival = await BeginRivalAsync(db);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM project_members WHERE project_id = {_project} FOR UPDATE", Ct);

        Task removal = _mona.Projects.RemoveMemberAsync(form, Ct);
        await _workspace.WaitForBlockedAsync(1);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR UPDATE", Ct);
        await rival.CommitAsync(Ct);

        await removal;
        Assert.Empty(await _mona.Projects.GetMembersAsync(_project, Ct));
    }

    [Fact]
    public async Task Removing_an_attachment_as_the_task_stops_being_readable_is_refused()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (design, TeamRole.Member));
        long project = await lina.CreateProjectAsync("Secret", (design, ItemVisibility.Private));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = design, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);
        long task = await lina.QuickAddAsync(project, "Plan");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_omar.Browser);
        await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "See", Links = [new NewLinkForm { Url = "https://drive.example/plan" }] }, Ct);
        long attachment = Assert.Single(Assert.Single(await comments.GetCommentsAsync(task, Ct)).Attachments!).Id;
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR NO KEY UPDATE", Ct);

        Task removal = _workspace.Server.Api<IAttachmentService>(_omar.Browser).RemoveAsync(attachment, Ct);
        await _workspace.WaitForBlockedAsync(1);
        await db.TeamMemberships.Where(member => member.PersonId == _omar.Id && member.TeamId == design).ExecuteDeleteAsync(Ct);
        await stall.CommitAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => removal);
    }

    [Fact]
    public async Task An_owner_leaving_while_another_is_named_is_not_recorded_as_cleared()
    {
        TestWorkspace.Member nora = await _workspace.AddPersonToAsync("Nora Saleh", (_art, TeamRole.Member));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR NO KEY UPDATE", Ct);

        Task naming = _mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _project, PersonId = nora.Id }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        Task removal = _workspace.Admin.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);
        await _workspace.WaitForBlockedAsync(2);
        await stall.CommitAsync(Ct);
        await naming;
        await removal;

        IProjectOverviewService overviews = _workspace.Server.Api<IProjectOverviewService>(nora.Browser);
        Assert.Equal(nora.Id, (await overviews.GetOverviewAsync(_project, Ct)).Owner?.Id);
        ProjectActivityView named = Assert.Single(await overviews.GetActivityAsync(_project, Ct), entry => entry.Kind == ProjectActivityKind.OwnerChanged);
        Assert.Equal(nora.Id, named.ToOwner?.Id);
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
    public async Task A_comment_posted_as_its_Status_update_is_deleted_is_refused()
    {
        long update = await PostStatusUpdateAsync();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_project} FOR NO KEY UPDATE", Ct);

        Task comment = StatusUpdateComments(_omar).AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = "Late." }, Ct);
        await _workspace.WaitForBlockedAsync(1);
        await db.StatusUpdates.Where(item => item.Id == update).ExecuteDeleteAsync(Ct);
        await stall.CommitAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => comment);
        Assert.False(await db.StatusUpdateComments.AnyAsync(item => item.StatusUpdateId == update, Ct));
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

    /// <summary>
    ///     Begins a transaction that never looks for a deadlock itself, so in a deadlock with Hasana's change it is the
    ///     change that is cancelled.
    /// </summary>
    private static async Task<IDbContextTransaction> BeginRivalAsync(HasanaDbContext db)
    {
        IDbContextTransaction rival = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync(NO_DEADLOCK_CHECK, Ct);
        return rival;
    }

    private Task<long> PostStatusUpdateAsync() =>
        _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private IStatusUpdateCommentService StatusUpdateComments(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateCommentService>(member.Browser);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(taskId, Ct);
}
