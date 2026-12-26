using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>A project whose tasks and rights change at random, the same way for the same <paramref name="random" />.</summary>
internal sealed class RandomProject(Random random)
{
    public const long FOLDED_SECTION = 31;
    public const int SUBTASK_FACTOR = 100;

    private const int FIRST_TASKS = 6;
    private const int MOST_TASKS = 10;

    private static readonly long?[] SECTIONS = [null, FOLDED_SECTION, 32];
    private static readonly string[] NAMES = ["Set up the rig", "راجع اللقطات", "Mix the sound", "Pick a palette"];
    private static readonly PersonSummary[] PEOPLE = [new(7, "Huda Karim", "huda@alnoor.example"), new(7, "Huda Al-Karim", "huda@alnoor.example"), new(8, "Mona Al-Saud", "mona@alnoor.example")];
    private static readonly DateOnly FIRST_DAY = new(2026, 12, 1);

    private readonly HashSet<long> _folded = [];
    private List<PlacedTask> _tasks = [];
    private Dictionary<long, TaskRowRights> _rights = [];
    private bool _canEdit = true;
    private long _lastId = DefaultServerAnswers.SETUP_TASK;

    /// <summary>The ids of the tasks, in the order added or shuffled.</summary>
    public IReadOnlyList<long> TaskIds => _tasks.Select(placed => placed.Task.Id).ToList();

    /// <summary>Fills the project with its first tasks.</summary>
    public RandomProject Start()
    {
        for (int count = 0; count < FIRST_TASKS; count++)
            Add();

        return this;
    }

    /// <summary>Makes one change and says which.</summary>
    public string Change()
    {
        switch (random.Next(12))
        {
            case 0 when _tasks.Count < MOST_TASKS:
                return $"add {Add()}";
            case 1 when _tasks.Count > 2:
                long removed = One().Task.Id;
                _tasks.RemoveAll(placed => placed.Task.Id == removed);
                return $"remove {removed}";
            case 2:
                PlacedTask[] shuffled = [.. _tasks];
                random.Shuffle(shuffled);
                _tasks = [.. shuffled];
                return "reorder";
            case 3:
                PlacedTask moved = One();
                Replace(moved with { SectionId = Of(SECTIONS) });
                return $"move {moved.Task.Id}";
            case 4 or 5:
                long id = One().Task.Id;
                _rights[id] = RightsTo(id);
                return $"rights to {id}: {_rights[id]}";
            case 6:
                _canEdit = !_canEdit;
                return $"can edit: {_canEdit}";
            default:
                PlacedTask changed = One();
                PlacedTask after = changed with { Task = Changed(changed.Task) };
                Replace(after);
                return $"change to {after.Task}";
        }
    }

    /// <summary>Folds or unfolds a section for the reader.</summary>
    public void Fold(FoldSectionForm form)
    {
        if (form.IsFolded)
            _folded.Add(form.SectionId);
        else
            _folded.Remove(form.SectionId);
    }

    /// <summary>The project as a new read answers it, sharing no list with another read.</summary>
    public ProjectDetail Read() => DefaultServerAnswers.LAUNCH_DETAIL with
    {
        CanEdit = _canEdit,
        FoldedSectionIds = [.. _folded],
        Sections = SECTIONS.Select(sectionId => new SectionView(sectionId, sectionId is null ? null : $"Section {sectionId}",
            _tasks.Where(placed => placed.SectionId == sectionId).Select(placed => Copy(placed.Task)).ToList())).ToList(),
    };

    /// <summary>The rights as a new read answers them, some tasks having none.</summary>
    public IReadOnlyList<TaskRowRights> ReadRights() =>
        _rights.Values.Select(rights => rights with { Dates = rights.Dates is { } dates ? dates with { } : null }).ToList();

    /// <summary>The task with <paramref name="taskId" /> as its pane or its unfolded subtasks read it.</summary>
    public TaskDetail ReadTask(long taskId)
    {
        TaskRow? parent = _tasks.Select(placed => placed.Task).FirstOrDefault(task => task.Id == taskId);
        TaskRow subtask = new(taskId * SUBTASK_FACTOR, $"Part of {parent?.Name}", parent?.Status ?? WorkStatus.ToDo, 0, DueDate: parent?.DueDate);
        return DefaultServerAnswers.SETUP_TASK_DETAIL with { Id = taskId, SubtaskSections = [new SectionView(null, null, [subtask])] };
    }

    /// <summary>Whether the row of the task with <paramref name="taskId" /> can unfold subtasks.</summary>
    public bool HasSubtasks(long taskId) => _tasks.Exists(placed => placed.Task.Id == taskId && placed.Task.SubtaskCount > 0);

    private long Add()
    {
        TaskRow task = new(++_lastId, Of(NAMES), WorkStatus.ToDo, 0);
        for (int count = 0; count < 6; count++)
            task = Changed(task);

        _tasks.Insert(random.Next(_tasks.Count + 1), new PlacedTask(Of(SECTIONS), task));
        if (IsHeads())
            _rights[task.Id] = RightsTo(task.Id);

        return task.Id;
    }

    /// <summary><paramref name="task" /> with one of its properties drawn anew.</summary>
    private TaskRow Changed(TaskRow task) => random.Next(19) switch
    {
        0 => task with { Name = Of(NAMES) },
        1 => task with { Status = Of(Enum.GetValues<WorkStatus>()) },
        2 => task with { SubtaskCount = random.Next(3) },
        3 => task with { Assignee = IsHeads() ? Of(PEOPLE) : null },
        4 => task with { IsReviewed = IsHeads() },
        5 => task with { IsToReassign = IsHeads() },
        6 => task with { DueDate = Day() },
        7 => task with { OriginalDueDate = Day() },
        8 => task with { PushCount = random.Next(3) },
        9 => task with { ShiftPushCount = random.Next(3) },
        10 => task with { IsLate = IsHeads() },
        11 => task with { IsPaused = IsHeads() },
        12 => task with { StatusName = IsHeads() ? "Art review" : null },
        13 => task with { StartDate = Day() },
        14 => task with { OpenBlockingCount = random.Next(3) },
        15 => task with { IsMilestone = IsHeads() },
        16 => task with { IsInIntake = IsHeads() },
        17 => task with { AssigneeTeamName = IsHeads() ? "Art" : null },
        _ => task with { Likes = new LikesView(PEOPLE.Select(person => person.Name).Take(random.Next(4)).ToList(), IsHeads()) },
    };

    private TaskRowRights RightsTo(long taskId) => new(taskId, IsHeads(), random.Next(4) == 0
        ? null
        : new TaskDateRights(taskId, random.Next(4) > 0, IsHeads(), "Design") { Stakes = new TaskDateStakes { HasRepeat = IsHeads(), RequestedDate = Day() } });

    private void Replace(PlacedTask placed) => _tasks[_tasks.FindIndex(other => other.Task.Id == placed.Task.Id)] = placed;

    private DateOnly? Day() => IsHeads() ? FIRST_DAY.AddDays(random.Next(60)) : null;

    private PlacedTask One() => _tasks[random.Next(_tasks.Count)];

    private T Of<T>(IReadOnlyList<T> values) => values[random.Next(values.Count)];

    private bool IsHeads() => random.Next(2) == 0;

    private static TaskRow Copy(TaskRow task) => task with
    {
        Assignee = task.Assignee is { } assignee ? assignee with { } : null,
        Likes = new LikesView([.. task.Likes.Names], task.Likes.IsLiked),
    };

    /// <summary>A task and the section it is in; null for none.</summary>
    private sealed record PlacedTask(long? SectionId, TaskRow Task);
}
