using Hasana.Application.Likes;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Tests;

/// <summary>My Tasks that change at random, the same way for the same <paramref name="random" />.</summary>
internal sealed class RandomMyTasks(Random random)
{
    private const int FIRST_TASKS = 7;
    private const int MOST_TASKS = 10;
    private const int MOST_SECTIONS = 3;
    private const int DAYS = 60;

    private static readonly string[] TASK_NAMES = ["Rig the cape", "راجع اللقطات", "Judge the walk", "Light the set"];
    private static readonly string[] SECTION_NAMES = ["Now", "لاحقًا", "Someday"];
    private static readonly PersonSummary ME = new(1, "Huda", "huda@alnoor.example");
    private static readonly DateOnly FIRST_DAY = new(2026, 12, 1);

    private readonly List<ListedTask> _tasks = [];
    private readonly Dictionary<long, TaskRowRights> _rights = [];

    /// <summary>The person's own sections by id, in order, each with its name.</summary>
    private readonly List<KeyValuePair<long, string>> _sections = [];

    private readonly HashSet<long> _folded = [];
    private List<MyTaskFoldKind> _openFolds = [MyTaskFoldKind.WaitingOnOthers, MyTaskFoldKind.CompletedThisWeek];
    private long _lastId = 10;

    /// <summary>Fills My Tasks with their first section and tasks.</summary>
    public RandomMyTasks Start()
    {
        AddSection();
        for (int count = 0; count < FIRST_TASKS; count++)
            AddTask();

        return this;
    }

    /// <summary>The id of one of the tasks.</summary>
    public long OneId() => One().Row.Task.Id;

    /// <summary>Makes one change and says which.</summary>
    public string Change() => random.Next(18) switch
    {
        0 when _tasks.Count < MOST_TASKS => $"add task {AddTask()}",
        1 when _tasks.Count > MOST_SECTIONS => Remove(One()),
        2 => Reorder(),
        3 or 4 => Replace(One() is var moved ? moved with { SectionId = SectionId() } : moved),
        5 => Replace(One() is var turned ? turned with { Part = Of(Enum.GetValues<Part>()) } : turned),
        6 => EndWaiting(),
        7 when _sections.Count < MOST_SECTIONS => $"add section {AddSection()}",
        8 when _sections.Count > 0 => RemoveSection(),
        9 when _sections.Count > 0 => RenameSection(),
        10 => Fold(),
        11 => GiveRights(One().Row.Task.Id),
        _ => Replace(One() is var changed ? changed with { Row = Changed(changed.Row) } : changed),
    };

    /// <summary>My Tasks as a new read of them answers, sharing no list with another read.</summary>
    public MyTasks Read() => new([GroupOf(null, null), .. _sections.Select(section => GroupOf(section.Key, section.Value))]);

    /// <summary>The rights as a new read answers them, some tasks having none.</summary>
    public IReadOnlyList<TaskRowRights> ReadRights() => _rights.Values.Select(rights => rights with { Dates = rights.Dates! with { } }).ToList();

    private MyTaskGroup GroupOf(long? sectionId, string? name) =>
        new(sectionId, name, RowsOf(sectionId, Part.YourMove), RowsOf(sectionId, Part.Waiting), RowsOf(sectionId, Part.Completed), [.. _openFolds]) { IsFolded = _folded.Contains(sectionId ?? 0) };

    private List<MyTaskRow> RowsOf(long? sectionId, Part part) => _tasks.Where(listed => listed.SectionId == sectionId && listed.Part == part).Select(listed => listed.Row with
    {
        Task = listed.Row.Task with { Likes = listed.Row.Task.Likes with { Names = [.. listed.Row.Task.Likes.Names] } },
        Owed = [.. listed.Row.Owed],
        WaitsOn = listed.Row.WaitsOn.Select(waited => waited with { }).ToList(),
    }).ToList();

    private long AddTask()
    {
        MyTaskRow row = new(new TaskRow(++_lastId, Of(TASK_NAMES), WorkStatus.ToDo, 0, ME), null, true);
        for (int count = 0; count < 6; count++)
            row = Changed(row);

        _tasks.Insert(random.Next(_tasks.Count + 1), new ListedTask(SectionId(), Of(Enum.GetValues<Part>()), row));
        GiveRights(_lastId);
        return _lastId;
    }

    private string Remove(ListedTask listed)
    {
        _tasks.Remove(listed);
        return $"remove task {listed.Row.Task.Id}";
    }

    private string Reorder()
    {
        ListedTask moved = One();
        _tasks.Remove(moved);
        _tasks.Insert(random.Next(_tasks.Count + 1), moved);
        return $"put task {moved.Row.Task.Id} elsewhere in the order";
    }

    /// <summary>Has every task that waits be completed without another change of it.</summary>
    private string EndWaiting()
    {
        for (int place = 0; place < _tasks.Count; place++)
            _tasks[place] = _tasks[place] with { Part = _tasks[place].Part == Part.Waiting ? Part.Completed : _tasks[place].Part };

        return "complete all that waits";
    }

    private long AddSection()
    {
        _sections.Insert(random.Next(_sections.Count + 1), new KeyValuePair<long, string>(++_lastId, Of(SECTION_NAMES)));
        return _lastId;
    }

    private string RemoveSection()
    {
        long removed = Of(_sections).Key;
        _sections.RemoveAll(section => section.Key == removed);
        for (int place = 0; place < _tasks.Count; place++)
            _tasks[place] = _tasks[place] with { SectionId = _tasks[place].SectionId == removed ? null : _tasks[place].SectionId };

        return $"remove section {removed}";
    }

    private string RenameSection()
    {
        int place = random.Next(_sections.Count);
        _sections[place] = new KeyValuePair<long, string>(_sections[place].Key, Of(SECTION_NAMES));
        return $"rename section to {_sections[place]}";
    }

    private string Fold()
    {
        long sectionId = SectionId() ?? 0;
        if (!_folded.Remove(sectionId) && IsHeads())
            _folded.Add(sectionId);

        _openFolds = new[] { MyTaskFoldKind.WaitingOnOthers, MyTaskFoldKind.CompletedThisWeek }.Where(_ => random.Next(4) > 0).ToList();
        return $"folded {string.Join(',', _folded)}, open {string.Join(',', _openFolds)}";
    }

    private string GiveRights(long taskId)
    {
        _rights[taskId] = new TaskRowRights(taskId, IsHeads(), new TaskDateRights(taskId, random.Next(4) > 0, IsHeads(), "Design") { Stakes = new TaskDateStakes { HasRepeat = IsHeads() } });
        return $"rights: {_rights[taskId]}";
    }

    private string Replace(ListedTask changed)
    {
        _tasks[_tasks.FindIndex(listed => listed.Row.Task.Id == changed.Row.Task.Id)] = changed;
        return $"change to {changed}";
    }

    /// <summary><paramref name="row" /> with one thing it shows drawn anew.</summary>
    private MyTaskRow Changed(MyTaskRow row)
    {
        TaskRow task = row.Task;
        return random.Next(20) switch
        {
            0 => row with { Task = task with { Name = Of(TASK_NAMES) } },
            1 => row with { Task = task with { Status = Of(Enum.GetValues<WorkStatus>()) } },
            2 or 3 => row with { Task = task with { DueDate = Day() } },
            4 => row with { Task = task with { StartDate = Day() } },
            5 => row with { Task = task with { Likes = new LikesView(TASK_NAMES.Take(random.Next(3)).ToList(), IsHeads()) } },
            6 => row with { Task = task with { SubtaskCount = random.Next(3), PushCount = random.Next(3) } },
            7 => row with { Task = task with { IsLate = IsHeads(), IsPaused = IsHeads() } },
            8 => row with { Task = task with { IsMilestone = IsHeads(), IsToReassign = IsHeads(), IsReviewed = IsHeads() } },
            9 => row with { Task = task with { StatusName = IsHeads() ? "Art review" : null } },
            10 => row with { ProjectName = IsHeads() ? "Spring release" : null },
            11 => row with { IsAssigned = IsHeads() },
            12 => row with { IsBack = IsHeads() },
            13 or 14 => row with { Owed = Enum.GetValues<OwedKind>().Where(_ => IsHeads()).Select(kind => new OwedOfKind(kind, random.Next(1, 3), Day())).ToList() },
            _ => row with { WaitsOn = new WaitedOn[] { new("Sara Nasser"), new(null) }.Take(random.Next(3)).ToList() },
        };
    }

    private long? SectionId() => _sections.Count > 0 && IsHeads() ? Of(_sections).Key : null;

    private DateOnly? Day() => IsHeads() ? FIRST_DAY.AddDays(random.Next(DAYS)) : null;

    private ListedTask One() => Of(_tasks);

    private T Of<T>(IReadOnlyList<T> values) => values[random.Next(values.Count)];

    private bool IsHeads() => random.Next(2) == 0;

    /// <summary>A task, the part of its group it is in, and the section that is; null for Recently assigned.</summary>
    private sealed record ListedTask(long? SectionId, Part Part, MyTaskRow Row);

    /// <summary>The part of its group a task is in.</summary>
    private enum Part
    {
        YourMove,
        Waiting,
        Completed,
    }
}
