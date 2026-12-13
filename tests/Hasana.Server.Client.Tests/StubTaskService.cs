using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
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
            [new SectionView(null, null, [new TaskRow(41, "Skeleton", WorkStatus.Done, 0), new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)])], null, true,
            [new TaskHomeView(StubProjectService.IDEAS, "أفكار", null, null, true)],
            [
                new TaskFieldView(1, "Notes", CustomFieldKind.Text, [], "Mind the hands", null, null),
                new TaskFieldView(2, "Story points", CustomFieldKind.Number, [], null, 3.5m, null),
                new TaskFieldView(3, "Size", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(10, "Small"), new CustomFieldOptionSummary(11, "Large")], null, null, 11),
            ],
            [new TagSummary(1, "Urgent", TagColour.Blue)], [new PersonSummary(7, "Huda Karim", "huda@alnoor.example")], false, true),
        [StubProjectService.REVIEW_TASK] = new TaskDetail(StubProjectService.REVIEW_TASK, StubProjectService.LAUNCH, "Launch", null, "Review shots",
            string.Empty, string.Empty, WorkStatus.ToDo, true, [new SectionView(null, null, [])], null, true, [], [], [], [], false, true),
        [41] = new TaskDetail(41, StubProjectService.LAUNCH, "Launch", StubProjectService.SETUP_TASK, "Skeleton", string.Empty, string.Empty, WorkStatus.Done, true, [new SectionView(null, null, [])], null, true, [], [], [], [], false, true),
    };

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    /// <summary>What <see cref="GetAssignableAsync" /> refuses with, or null to return assignable people.</summary>
    public Refusal? AssignableRefusal { get; set; }

    /// <summary>What <see cref="GetDestinationsAsync" /> refuses with, or null to return destination teams.</summary>
    public Refusal? DestinationsRefusal { get; set; }

    public List<QuickAddForm> QuickAdds { get; } = new();

    public List<NewSubtaskForm> Subtasks { get; } = new();

    public List<TaskRenameForm> Renames { get; } = new();

    public List<TaskDescriptionForm> Descriptions { get; } = new();

    public List<string> Previews { get; } = new();

    public List<TaskStatusForm> Statuses { get; } = new();

    public List<MoveSubtaskForm> Moves { get; } = new();

    public List<AssignTaskForm> Assignments { get; } = new();

    public List<ReturnTaskForm> Returns { get; } = new();

    public List<SendToTeamForm> HandOffs { get; } = new();

    /// <summary>The teams the pane offers for any task; none until a test adds some.</summary>
    public List<TeamChoice> Destinations { get; } = new();

    /// <summary>The people the pane offers for any task.</summary>
    public List<PersonSummary> Assignable { get; } = new() { new PersonSummary(7, "Huda Karim", "huda@alnoor.example"), new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example") };

    public Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken) =>
        Tasks.TryGetValue(taskId, out TaskDetail? task) ? Task.FromResult(task) : throw new RefusedException(Application.Refusals.Refusal.UnknownTask);

    public Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        QuickAdds.Add(new QuickAddForm { ProjectId = form.ProjectId, SectionId = form.SectionId, Name = form.Name });
        return Task.FromResult(300L + QuickAdds.Count);
    }

    public Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken) =>
        AssignableRefusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult<IReadOnlyList<PersonSummary>>(Assignable);

    public Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Assignments.Add(new AssignTaskForm { TaskId = form.TaskId, PersonId = form.PersonId, TeamId = form.TeamId });
        if (form.TeamId is null)
            Tasks[form.TaskId] = Tasks[form.TaskId] with { Assignee = Assignable.Single(person => person.Id == form.PersonId) };

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken) =>
        DestinationsRefusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult<IReadOnlyList<TeamChoice>>(Destinations);

    public Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Returns.Add(new ReturnTaskForm { TaskId = form.TaskId, Note = form.Note });
        return Task.CompletedTask;
    }

    public Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        HandOffs.Add(new SendToTeamForm { TaskId = form.TaskId, TeamId = form.TeamId });
        return Task.CompletedTask;
    }

    public Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Subtasks.Add(new NewSubtaskForm { ParentId = form.ParentId, SectionId = form.SectionId, Name = form.Name });
        return Task.FromResult(400L + Subtasks.Count);
    }

    public Task RenameTaskAsync(TaskRenameForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Renames.Add(new TaskRenameForm { TaskId = form.TaskId, Name = form.Name });
        return Task.CompletedTask;
    }

    public Task DescribeTaskAsync(TaskDescriptionForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        if (form.PreviousDescription != Tasks[form.TaskId].Description)
            throw new RefusedException(Application.Refusals.Refusal.DescriptionChanged);

        Descriptions.Add(new TaskDescriptionForm { TaskId = form.TaskId, Description = form.Description, PreviousDescription = form.PreviousDescription });
        Describe(form.TaskId, form.Description);
        return Task.CompletedTask;
    }

    /// <summary>Gives a task the description another person saved.</summary>
    public void Describe(long taskId, string description) =>
        Tasks[taskId] = Tasks[taskId] with { Description = description, DescriptionHtml = $"<p>{description}</p>" };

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
        Moves.Add(form);
        return Task.CompletedTask;
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
