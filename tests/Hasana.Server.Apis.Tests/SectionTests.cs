using Hasana.Application.Activity;
using Hasana.Application.Deletion;
using Hasana.Application.Jobs;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class SectionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 15;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Subtasks_are_grouped_in_sections_listed_after_those_in_no_section()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        await AddSubtaskSectionAsync("Colour");
        await AddSubtaskAsync("Outline", ink);
        await AddSubtaskAsync("Brief");
        await AddSubtaskAsync("Line weight", ink);

        TaskDetail task = await _mona.Tasks.GetTaskAsync(_task, Ct);

        Assert.Equal(["-: Brief", "Ink: Outline, Line weight", "Colour: "], Laid(task.SubtaskSections));
        Assert.Equal(["Brief", "Outline", "Line weight"], task.Subtasks.Select(subtask => subtask.Name));
    }

    [Fact]
    public async Task Subtask_sections_are_renamed_and_reordered()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        long colour = await AddSubtaskSectionAsync("Colour");
        long review = await AddSubtaskSectionAsync("Review");

        await _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = ink, Name = " Inking " }, Ct);
        await _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = review, Places = -9 }, Ct);
        await _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = colour, Places = -1 }, Ct);
        await AddSubtaskSectionAsync("Ship");

        Assert.Equal(["-: ", "Review: ", "Colour: ", "Inking: ", "Ship: "], await SubtaskLayoutAsync());
    }

    [Fact]
    public async Task Removing_a_subtask_section_keeps_its_subtasks_after_those_in_no_section_in_the_same_order()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        long colour = await AddSubtaskSectionAsync("Colour");
        long first = await AddSubtaskAsync("Outline", ink);
        long second = await AddSubtaskAsync("Line weight", ink);
        await AddSubtaskAsync("Brief");
        await AddSubtaskAsync("Palette", colour);
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = first, SectionId = ink, NeighbourId = second, IsAfterNeighbour = true });

        await _mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _task, SectionId = ink }, Ct);
        await AddSubtaskAsync("Proof");

        Assert.Equal(["-: Brief, Line weight, Outline, Proof", "Colour: Palette"], await SubtaskLayoutAsync());
    }

    [Fact]
    public async Task A_subtask_moves_within_its_section_and_between_sections()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        long brief = await AddSubtaskAsync("Brief");
        long outline = await AddSubtaskAsync("Outline", ink);
        long weight = await AddSubtaskAsync("Line weight", ink);

        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = weight, SectionId = ink, NeighbourId = outline });
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = brief, SectionId = ink, NeighbourId = outline, IsAfterNeighbour = true });
        Assert.Equal(["-: ", "Ink: Line weight, Outline, Brief"], await SubtaskLayoutAsync());

        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = outline });
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = brief });
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = brief, NeighbourId = outline });
        Assert.Equal(["-: Brief, Outline", "Ink: Line weight"], await SubtaskLayoutAsync());
    }

    [Fact]
    public async Task Unknown_sections_blank_names_and_foreign_neighbours_of_subtasks_are_refused()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        long other = await _mona.QuickAddAsync(_project, "Ink the hero");
        long foreign = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = other, Name = "Elsewhere" }, Ct);
        long subtask = await AddSubtaskAsync("Outline");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName, () => AddSubtaskSectionAsync(" "));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName,
            () => _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = ink, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection,
            () => _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = foreign, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection,
            () => _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = foreign, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection,
            () => _mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _task, SectionId = foreign }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => AddSubtaskAsync("Ink", foreign));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, SectionId = foreign }));
        await TestWorkspace.AssertRefusedAsync(Refusal.NeighbourNotInSection, () => MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, SectionId = ink, NeighbourId = subtask }));
    }

    [Fact]
    public async Task A_subtask_has_sections_of_its_own_for_its_subtasks()
    {
        long subtask = await AddSubtaskAsync("Outline");
        long deeper = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Head" }, Ct);
        long section = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = deeper, Name = "Face" }, Ct);
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = deeper, SectionId = section, Name = "Eyes" }, Ct);

        Assert.Equal(["-: ", "Face: Eyes"], Laid((await _mona.Tasks.GetTaskAsync(deeper, Ct)).SubtaskSections));
    }

    [Fact]
    public async Task An_assignee_who_cannot_read_the_project_changes_the_sections_of_their_task_s_subtasks()
    {
        long secret = await _mona.CreateProjectAsync("Reorg", (_art, ItemVisibility.Private));
        long writing = await _workspace.CreateTeamAsync("Writing");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (writing, TeamRole.Member));
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (writing, TeamRole.Lead));
        long task = await _mona.QuickAddAsync(secret, "Plan the reorg");
        await _mona.AssignTeamAsync(task, writing);
        await huda.AcceptAsync(task, omar.Id);

        long section = await omar.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = task, Name = "Draft" }, Ct);
        await omar.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, SectionId = section, Name = "Outline" }, Ct);
        await huda.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = task, SectionId = section, Name = "First draft" }, Ct);

        Assert.Equal(["-: ", "First draft: Outline"], Laid((await omar.Tasks.GetTaskAsync(task, Ct)).SubtaskSections));
    }

    [Fact]
    public async Task Whoever_may_not_change_a_task_changes_none_of_its_subtask_sections()
    {
        long section = await AddSubtaskSectionAsync("Ink");
        long subtask = await AddSubtaskAsync("Outline");
        long secret = await _mona.CreateProjectAsync("Reorg", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Plan the reorg");
        long hiddenSection = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = hidden, Name = "Draft" }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        foreach ((Refusal refusal, long task, long target) in new[] { (Refusal.ProjectChangeNotAllowed, _task, section), (Refusal.UnknownTask, hidden, hiddenSection) })
        {
            await TestWorkspace.AssertRefusedAsync(refusal, () => omar.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = task, Name = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(refusal, () => omar.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = task, SectionId = target, Name = "Mine" }, Ct));
            await TestWorkspace.AssertRefusedAsync(refusal, () => omar.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = task, SectionId = target, Places = 1 }, Ct));
            await TestWorkspace.AssertRefusedAsync(refusal, () => omar.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = task, SectionId = target }, Ct));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, SectionId = section }, Ct));
    }

    [Fact]
    public async Task Changes_to_subtask_sections_show_in_the_parent_task_s_activity()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        long colour = await AddSubtaskSectionAsync("Colour");
        long outline = await AddSubtaskAsync("Outline");
        await _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = ink, Name = "Inking" }, Ct);
        await _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = ink, Name = "Inking" }, Ct);
        await _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = colour, Places = -1 }, Ct);
        await _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = colour, Places = -1 }, Ct);
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = outline, SectionId = ink });
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = outline, SectionId = ink });
        await MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = outline });
        await _mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _task, SectionId = colour }, Ct);

        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

        Assert.Equal(
            [
                (ActivityKind.SubtaskSectionAdded, null, "Ink"),
                (ActivityKind.SubtaskSectionAdded, null, "Colour"),
                (ActivityKind.SubtaskSectionRenamed, "Ink", "Inking"),
                (ActivityKind.SubtaskSectionMoved, null, "Colour"),
                (ActivityKind.SubtaskSectioned, "Outline", "Inking"),
                (ActivityKind.SubtaskSectioned, "Outline", null),
                (ActivityKind.SubtaskSectionRemoved, "Colour", null),
            ],
            history.Reverse().Where(entry => entry.Kind is not (ActivityKind.Created or ActivityKind.SubtaskAdded)).Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task Removing_a_subtask_section_closes_the_gap_in_the_positions_of_the_sections_left()
    {
        long ink = await AddSubtaskSectionAsync("Ink");
        await AddSubtaskSectionAsync("Colour");
        await AddSubtaskSectionAsync("Review");

        await _mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _task, SectionId = ink }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal([1, 2], await db.SubtaskSections.Where(section => section.TaskId == _task).OrderBy(section => section.Position).Select(section => section.Position).ToListAsync(Ct));
    }

    [Fact]
    public async Task Removing_a_project_s_section_closes_the_gap_in_the_positions_of_the_sections_left()
    {
        long ink = await AddProjectSectionAsync("Ink");
        await AddProjectSectionAsync("Colour");
        await AddProjectSectionAsync("Ship");

        await _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = ink }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal([1, 2], await db.Sections.Where(section => section.ProjectId == _project).OrderBy(section => section.Position).Select(section => section.Position).ToListAsync(Ct));
    }

    [Fact]
    public async Task Renaming_a_section_to_its_current_trimmed_name_reaches_nobody()
    {
        long projectSection = await AddProjectSectionAsync("Ink");
        long subtaskSection = await AddSubtaskSectionAsync("Colour");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
        ChangeSignal onProject = new();
        ChangeSignal onTask = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(omar.Browser);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _task), onTask.SignalAsync);

        await _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = projectSection, Name = " Ink " }, Ct);
        await _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = subtaskSection, Name = " Colour " }, Ct);

        await onProject.AssertNoneAsync();
        await onTask.AssertNoneAsync();

        await _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = projectSection, Name = "Inking" }, Ct);
        await _mona.SubtaskSections.RenameSectionAsync(new RenameSectionForm { OwnerId = _task, SectionId = subtaskSection, Name = "Colouring" }, Ct);
        await onProject.WaitAsync();
        await onTask.WaitAsync();
    }

    [Fact]
    public async Task A_project_s_sections_are_renamed_and_reordered()
    {
        long ink = await AddProjectSectionAsync("Ink");
        long colour = await AddProjectSectionAsync("Colour");

        await _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = ink, Name = " Inking " }, Ct);
        await _mona.Projects.MoveSectionAsync(new MoveSectionForm { OwnerId = _project, SectionId = colour, Places = -1 }, Ct);
        await AddProjectSectionAsync("Ship");

        Assert.Equal(["-: Sketch the hero", "Colour: ", "Inking: ", "Ship: "], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task Removing_a_project_s_section_keeps_every_task_after_those_in_no_section_in_the_same_order()
    {
        long ink = await AddProjectSectionAsync("Ink");
        long first = await AddTaskAsync("Outline", ink);
        long done = await AddTaskAsync("Line weight", ink);
        await AddTaskAsync("Shading", ink);
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = first, ProjectId = _project, SectionId = ink, NeighbourId = done, IsAfterNeighbour = true }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);

        await _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = ink }, Ct);
        await _mona.QuickAddAsync(_project, "Proof");

        Assert.Equal(["-: Sketch the hero, Line weight, Outline, Shading, Proof"], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task Undoing_the_removal_of_a_project_s_section_puts_it_its_place_and_its_tasks_back_in_order_apart_from_those_moved_elsewhere_since()
    {
        long ink = await AddProjectSectionAsync("Ink");
        long colour = await AddProjectSectionAsync("Colour");
        await AddProjectSectionAsync("Ship");
        long outline = await AddTaskAsync("Outline", colour);
        long left = await AddTaskAsync("Left", colour);
        long returned = await AddTaskAsync("Returned", colour);
        await AddTaskAsync("Shading", colour);
        long deleted = await AddTaskAsync("Deleted", colour);
        await _mona.Projects.FoldSectionAsync(new FoldSectionForm { ProjectId = _project, SectionId = colour, IsFolded = true }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));

        await RemoveProjectSectionAsync(colour);
        await MoveTaskAsync(new MoveTaskForm { TaskId = left, SectionId = ink });
        await MoveTaskAsync(new MoveTaskForm { TaskId = returned, SectionId = ink });
        await MoveTaskAsync(new MoveTaskForm { TaskId = returned });
        await MoveTaskAsync(new MoveTaskForm { TaskId = outline, NeighbourId = returned, IsAfterNeighbour = true });
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(deleted, Ct);
        await omar.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = colour }, Ct);
        await RestoreProjectSectionAsync(colour);
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = deleted }, Ct);

        Assert.Equal(["-: Sketch the hero, Returned", "Ink: Left", "Colour: Outline, Shading, Deleted", "Ship: "], await ProjectLayoutAsync());
        Assert.Equal([colour], (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).FoldedSectionIds);

        await RemoveProjectSectionAsync(colour);
        await RestoreProjectSectionAsync(colour);
        Assert.Equal(["-: Sketch the hero, Returned", "Ink: Left", "Colour: Outline, Shading, Deleted", "Ship: "], await ProjectLayoutAsync());
    }

    [Theory]
    [InlineData(new[] { 0, 1 }, new[] { 0, 1 })]
    [InlineData(new[] { 0, 1 }, new[] { 1, 0 })]
    [InlineData(new[] { 1, 0 }, new[] { 0, 1 })]
    [InlineData(new[] { 1, 0 }, new[] { 1, 0 })]
    [InlineData(new[] { 1, 0, 2 }, new[] { 2, 0, 1 })]
    [InlineData(new[] { 2, 1, 0 }, new[] { 2, 1, 0 })]
    public async Task Sections_removed_and_put_back_in_any_order_stand_in_their_places_again(int[] removed, int[] restored)
    {
        long[] sections = [await AddProjectSectionAsync("A"), await AddProjectSectionAsync("B"), await AddProjectSectionAsync("C")];

        foreach (int index in removed)
            await RemoveProjectSectionAsync(sections[index]);

        foreach (int index in restored)
            await RestoreProjectSectionAsync(sections[index]);

        Assert.Equal(["-: Sketch the hero", "A: ", "B: ", "C: "], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task A_section_moved_while_another_was_removed_comes_back_where_it_was_moved_to()
    {
        long[] sections = [await AddProjectSectionAsync("A"), await AddProjectSectionAsync("B"), await AddProjectSectionAsync("C")];
        await RemoveProjectSectionAsync(sections[1]);
        await _mona.Projects.MoveSectionAsync(new MoveSectionForm { OwnerId = _project, SectionId = sections[2], Places = -1 }, Ct);
        await RemoveProjectSectionAsync(sections[2]);

        await RestoreProjectSectionAsync(sections[1]);
        await RestoreProjectSectionAsync(sections[2]);

        Assert.Equal(["-: Sketch the hero", "C: ", "A: ", "B: "], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task The_removal_of_a_project_s_section_can_be_undone_for_5_minutes_by_whoever_may_change_the_project()
    {
        long ink = await AddProjectSectionAsync("Ink");
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        await AddTaskAsync("Outline", ink);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await RemoveProjectSectionAsync(ink);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = ink }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => _mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = other, SectionId = ink }, Ct));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await RestoreProjectSectionAsync(ink);
        await RemoveProjectSectionAsync(ink);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoExpired, () => RestoreProjectSectionAsync(ink));
        Assert.Equal(["-: Sketch the hero, Outline"], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task A_removed_section_is_forgotten_only_once_it_can_no_longer_be_put_back()
    {
        long ink = await AddProjectSectionAsync("Ink");
        long outline = await AddTaskAsync("Outline", ink);
        await RemoveProjectSectionAsync(ink);

        await ExpireAsync(ink);
        await RestoreProjectSectionAsync(ink);
        Assert.Equal(["-: Sketch the hero", "Ink: Outline"], await ProjectLayoutAsync());

        await RemoveProjectSectionAsync(ink);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await ExpireAsync(ink);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.RemovedSections.AnyAsync(Ct));
        Assert.Null(await db.TaskHomes.Where(home => home.TaskId == outline).Select(home => home.RemovedSectionId).SingleAsync(Ct));
        Assert.Equal(["-: Sketch the hero, Outline"], await ProjectLayoutAsync());
    }

    [Fact]
    public async Task Only_whoever_works_on_a_project_changes_its_sections()
    {
        long section = await AddProjectSectionAsync("Ink");
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = section, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Projects.MoveSectionAsync(new MoveSectionForm { OwnerId = _project, SectionId = section, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = section }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection,
            () => _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = other, SectionId = section }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName,
            () => _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = section, Name = " " }, Ct));
    }

    [Fact]
    public async Task A_task_dropped_in_a_project_s_section_while_it_is_removed_is_kept()
    {
        for (int race = 0; race < RACES; race++)
        {
            long section = await AddProjectSectionAsync($"Race {race}");
            long task = await _mona.QuickAddAsync(_project, $"Task {race}");
            string added = $"Added {race}";

            await Task.WhenAll(
                _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = section }, Ct),
                AllowRemovedSectionAsync(() => _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _project, SectionId = section }, Ct)),
                AllowRemovedSectionAsync(() => AddTaskAsync(added, section)),
                AllowRemovedSectionAsync(() => _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = section, Name = "Late" }, Ct)));

            ProjectDetail detail = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);
            Assert.Single(detail.Sections);
            Assert.Contains(detail.Sections[0].Tasks, row => row.Id == task);
        }
    }

    [Fact]
    public async Task A_subtask_dropped_in_a_section_while_it_is_removed_is_kept()
    {
        for (int race = 0; race < RACES; race++)
        {
            long section = await AddSubtaskSectionAsync($"Race {race}");
            long subtask = await AddSubtaskAsync($"Subtask {race}");
            string added = $"Added {race}";

            await Task.WhenAll(
                _mona.SubtaskSections.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _task, SectionId = section }, Ct),
                AllowRemovedSectionAsync(() => MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, SectionId = section })),
                AllowRemovedSectionAsync(() => AddSubtaskAsync(added, section)),
                AllowRemovedSectionAsync(() => _mona.SubtaskSections.MoveSectionAsync(new MoveSectionForm { OwnerId = _task, SectionId = section, Places = -1 }, Ct)));

            TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
            Assert.Single(detail.SubtaskSections);
            Assert.Contains(detail.Subtasks, row => row.Id == subtask);
        }
    }

    private static IEnumerable<string> Laid(IEnumerable<SectionView> sections) =>
        sections.Select(section => $"{section.Name ?? "-"}: {string.Join(", ", section.Tasks.Select(task => task.Name))}");

    private static async Task AllowRemovedSectionAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (RefusedException refused)
        {
            Assert.Equal(Refusal.UnknownSection, refused.Reason);
        }
    }

    private Task<long> AddSubtaskSectionAsync(string name) =>
        _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _task, Name = name }, Ct);

    private Task<long> AddProjectSectionAsync(string name) =>
        _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = name }, Ct);

    private Task<long> AddSubtaskAsync(string name, long? sectionId = null) =>
        _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, SectionId = sectionId, Name = name }, Ct);

    private Task<long> AddTaskAsync(string name, long sectionId) =>
        _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = sectionId, Name = name });

    private Task RemoveProjectSectionAsync(long sectionId) => _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = sectionId }, Ct);

    private Task RestoreProjectSectionAsync(long sectionId) => _mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = sectionId }, Ct);

    private Task MoveTaskAsync(MoveTaskForm form)
    {
        form.ProjectId = _project;
        return _mona.Homes.MoveTaskAsync(form, Ct);
    }

    private async Task ExpireAsync(long sectionId)
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJobHandler<RemovedSectionExpiry>>().HandleAsync(new RemovedSectionExpiry(sectionId), Ct);
    }

    private Task MoveSubtaskAsync(MoveSubtaskForm form) => _mona.Tasks.MoveSubtaskAsync(form, Ct);

    private async Task<IEnumerable<string>> SubtaskLayoutAsync() => Laid((await _mona.Tasks.GetTaskAsync(_task, Ct)).SubtaskSections);

    private async Task<IEnumerable<string>> ProjectLayoutAsync() => Laid((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections);
}
