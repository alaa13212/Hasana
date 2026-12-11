using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITaskService" /> whose tasks the test sets and whose changes it records.</summary>
internal sealed class StubTaskService : ITaskService
{
    public Dictionary<long, TaskDetail> Tasks { get; } = new()
    {
        [StubProjectService.SETUP_TASK] = new TaskDetail(StubProjectService.SETUP_TASK, StubProjectService.LAUNCH, "Launch", null, "Set up the rig",
            "Rig the **hero**", "<p>Rig the <strong>hero</strong></p>", WorkStatus.InProgress, true,
            [new TaskRow(41, "Skeleton", WorkStatus.Done, 0), new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)], null),
        [StubProjectService.REVIEW_TASK] = new TaskDetail(StubProjectService.REVIEW_TASK, StubProjectService.LAUNCH, "Launch", null, "Review shots",
            string.Empty, string.Empty, WorkStatus.ToDo, true, [], null),
        [41] = new TaskDetail(41, StubProjectService.LAUNCH, "Launch", StubProjectService.SETUP_TASK, "Skeleton", string.Empty, string.Empty, WorkStatus.Done, true, [], null),
    };

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<QuickAddForm> QuickAdds { get; } = new();

    public List<NewSubtaskForm> Subtasks { get; } = new();

    public List<TaskEditForm> Edits { get; } = new();

    public List<string> Previews { get; } = new();

    public List<TaskStatusForm> Statuses { get; } = new();

    public List<MoveSubtaskForm> Moves { get; } = new();

    public Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken) =>
        Tasks.TryGetValue(taskId, out TaskDetail? task) ? Task.FromResult(task) : throw new RefusedException(Application.Refusals.Refusal.UnknownTask);

    public Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        QuickAdds.Add(new QuickAddForm { ProjectId = form.ProjectId, SectionId = form.SectionId, Name = form.Name });
        return Task.FromResult(300L + QuickAdds.Count);
    }

    public Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        return Task.CompletedTask;
    }

    public Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Subtasks.Add(new NewSubtaskForm { ParentId = form.ParentId, Name = form.Name });
        return Task.FromResult(400L + Subtasks.Count);
    }

    public Task EditTaskAsync(TaskEditForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Edits.Add(new TaskEditForm { TaskId = form.TaskId, Name = form.Name, Description = form.Description });
        return Task.CompletedTask;
    }

    public Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Previews.Add(markdown);
        return Task.FromResult($"<p>preview of {markdown}</p>");
    }

    public Task SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Statuses.Add(new TaskStatusForm { TaskId = form.TaskId, Status = form.Status });
        return Task.CompletedTask;
    }

    public Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Moves.Add(new MoveSubtaskForm { SubtaskId = form.SubtaskId, Places = form.Places });
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
