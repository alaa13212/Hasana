using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Server.Apis.Tests;

/// <summary>Duplicating tasks of Art's project on a Wednesday; Huda leads Air and Rami works in it.</summary>
public sealed class TaskCopyTests(PostgresContainer postgres) : TaskTemplateTestsBase(postgres)
{
    private static readonly DateOnly SUNDAY = WEDNESDAY.AddDays(4);

    [Fact]
    public async Task The_copy_stands_right_after_the_task_as_open_work_with_what_it_carries_and_none_of_its_talk()
    {
        long section = await Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = Cast.ProjectId, Name = "Doing" }, Ct);
        long task = await Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, SectionId = section, Name = "Poster", AssigneeId = Mona.Id, DueDate = SUNDAY });
        await Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, SectionId = section, Name = "After" });
        await Mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = task, Description = "In **two** sizes" }, Ct);
        long field = await Templates.AddFieldAsync(Cast.ProjectId, "Points");
        await Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Number = 3 }, Ct);
        await Sami.Followers.FollowTaskAsync(task, Ct);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        TaskDetail copy = await ReadAsync(await DuplicateAsync(Mona, task));

        Assert.Equal(("Second poster", "In **two** sizes", WorkStatus.ToDo, Mona.Id, SUNDAY), (copy.Name, copy.Description, copy.Status, copy.Assignee?.Id, copy.DueDate));
        Assert.Equal(3, Assert.Single(copy.Fields, item => item.FieldId == field).Number);
        Assert.Equal([Mona.Id], copy.Followers.Select(follower => follower.Id));
        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct);
        Assert.Equal(["Poster", "Second poster", "After"], project.Sections.Single(listed => listed.Id == section).Tasks.Select(row => row.Name));
    }

    [Fact]
    public async Task Subtasks_come_along_in_their_sections_and_a_date_that_has_passed_does_not()
    {
        long task = await AddAsync("Poster");
        long section = await Mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = task, Name = "Print" }, Ct);
        await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Draw" }, Ct);
        long print = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, SectionId = section, Name = "Order paper", AssigneeId = Mona.Id, DueDate = WEDNESDAY }, Ct);
        await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = print, Name = "Compare prices" }, Ct);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = print, Status = WorkStatus.Done }, Ct);
        Cast.MoveTo(SUNDAY);

        TaskDetail copy = await ReadAsync(await DuplicateAsync(Mona, task));

        Assert.Equal([(null, "Draw"), ("Print", "Order paper")], copy.SubtaskSections.SelectMany(listed => listed.Tasks.Select(row => (listed.Name, row.Name))));
        TaskRow ordered = copy.Subtasks[1];
        Assert.Equal((WorkStatus.ToDo, (DateOnly?)null, Mona.Id), (ordered.Status, ordered.DueDate, ordered.Assignee?.Id));
        Assert.Equal("Compare prices", Assert.Single((await ReadAsync(ordered.Id)).Subtasks).Name);
    }

    [Fact]
    public async Task The_copy_of_a_subtask_stands_right_after_it_under_the_same_task()
    {
        long task = await AddAsync("Poster");
        long draw = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Draw" }, Ct);
        await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Print" }, Ct);

        long copy = await DuplicateAsync(Mona, draw);

        Assert.Equal(task, (await ReadAsync(copy)).ParentId);
        Assert.Equal(["Draw", "Second poster", "Print"], (await ReadAsync(task)).Subtasks.Select(row => row.Name));
    }

    [Fact]
    public async Task Only_whoever_works_on_the_project_duplicates_a_task_and_the_pane_says_who()
    {
        long task = await AddAsync("Poster");

        Assert.True((await ReadAsync(task)).CanDuplicate);
        Assert.False((await Cast.Omar.Tasks.GetTaskAsync(task, Ct)).CanDuplicate);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => DuplicateAsync(Cast.Omar, task));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => DuplicateAsync(Mona, 999_999));
    }

    [Fact]
    public async Task A_task_with_more_subtasks_than_a_copy_takes_is_refused()
    {
        long task = await AddAsync("Poster");
        for (int added = 0; added <= TaskTemplate.MAX_SUBTASKS; added += TaskNamesFormBase.MAX_TASKS)
            await Mona.Tasks.AddSubtasksAsync(new NewSubtasksForm { ParentId = task, Names = Enumerable.Range(added, Math.Min(TaskNamesFormBase.MAX_TASKS, TaskTemplate.MAX_SUBTASKS + 1 - added)).Select(number => $"Part {number}").ToList() }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySubtasksToDuplicate, () => DuplicateAsync(Mona, task));
    }

    [Fact]
    public async Task Two_duplicates_at_once_both_stand_and_a_copy_can_be_deleted_by_whoever_made_it()
    {
        long task = await AddAsync("Poster");

        long[] copies = await Task.WhenAll(DuplicateAsync(Mona, task), DuplicateAsync(Sami, task));

        Assert.Equal(2, copies.Distinct().Count());
        Assert.True((await Mona.Tasks.GetTaskAsync(copies[0], Ct)).CanDelete);
    }

    private Task<long> AddAsync(string name) => Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = name });

    private Task<TaskDetail> ReadAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);

    private Task<long> DuplicateAsync(TestWorkspace.Member member, long taskId) =>
        Workspace.Server.Api<ITaskCopyService>(member.Browser).DuplicateAsync(new DuplicateTaskForm { TaskId = taskId, Name = " Second poster " }, Ct);
}
