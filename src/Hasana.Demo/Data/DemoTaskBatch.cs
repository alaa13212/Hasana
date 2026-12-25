using System.Text.Json;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- the demo data file sets these properties, not this code.

namespace Hasana.Demo.Data;

/// <summary>A run of ordinary tasks spread evenly over the Due dates from <paramref name="From" /> to <paramref name="Until" />.</summary>
/// <param name="To">The people who have them, in turn.</param>
internal sealed record DemoTaskBatch(DemoTaskBatchState State, int From, int Until, IReadOnlyList<string> Names, IReadOnlyList<string> To)
{
    /// <summary>Every this many done tasks, one was finished late.</summary>
    private const int LATE_EVERY = 5;

    private const int CREATED_BEFORE = 9;
    private const int STARTED_BEFORE = 4;

    public string? Section { get; init; }
    public string? By { get; init; }
    public string? Team { get; init; }

    /// <summary>The values of custom fields, which the tasks take in turn.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<JsonElement>> Fields { get; init; } = new Dictionary<string, IReadOnlyList<JsonElement>>();

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IEnumerable<DemoTask> ToTasks() => Names.Select((name, index) =>
    {
        int due = Names.Count == 1 ? Until : From + (Until - From) * index / (Names.Count - 1);
        int created = Math.Min(due - CREATED_BEFORE - index % LATE_EVERY, State == DemoTaskBatchState.Done ? int.MaxValue : -1 - index % LATE_EVERY);
        int done = Math.Min(index % LATE_EVERY == LATE_EVERY - 1 ? due + 2 : due - index % 2, 0);
        return new DemoTask(name)
        {
            Section = Section,
            By = By,
            To = To.Count == 0 ? null : To[index % To.Count],
            Team = Team,
            Created = created,
            Started = State switch
            {
                DemoTaskBatchState.Done => due - STARTED_BEFORE,
                DemoTaskBatchState.Doing => Math.Min(due - STARTED_BEFORE, 0),
                _ => null,
            },
            Due = due,
            Done = State == DemoTaskBatchState.Done ? done : null,
            Fields = Fields.ToDictionary(field => field.Key, field => field.Value[index % field.Value.Count]),
            Tags = Tags.Count == 0 ? [] : [Tags[index % Tags.Count]],
        };
    });
}

internal enum DemoTaskBatchState
{
    Done,
    Doing,
    ToDo,
}
