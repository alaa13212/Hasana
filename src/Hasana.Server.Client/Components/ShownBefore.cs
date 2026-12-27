using Hasana.Application.Goals;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

internal sealed class ShownBefore(TimeProvider clock) : IShownBefore
{
    /// <summary>How many things are kept; the oldest go first.</summary>
    internal const int MOST_COUNT = 40;

    /// <summary>How long after it was read a thing is still shown.</summary>
    internal static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    /// <summary>What shows the same things, each of which a change of another outdates.</summary>
    private static readonly Type[][] ALIKE =
    [
        [typeof(ProjectDetail), typeof(ProjectOverview), typeof(IReadOnlyList<ProjectSummary>), typeof(PortfolioDetail)],
        [typeof(GoalView), typeof(GoalList)],
    ];

    private readonly Dictionary<(Type Type, object Key), Kept> _kept = new();

    public ShownState<T>? Find<T>(object key) where T : class =>
        _kept.GetValueOrDefault((typeof(T), key)) is { State: ShownState<T> state } kept && clock.GetElapsedTime(kept.At) <= LIFETIME ? state : null;

    public void Keep<T>(object key, ShownState<T> state) where T : class
    {
        _kept[(typeof(T), key)] = new Kept(state, clock.GetTimestamp());
        while (_kept.Count > MOST_COUNT)
            _kept.Remove(_kept.MinBy(kept => kept.Value.At).Key);
    }

    public void Change<T>(KeptChange<T> change) where T : class
    {
        ShownState<T> state = Find<T>(change.Key) ?? new ShownState<T>(null);
        if (state.Shown is null)
            Keep(change.Key, state);

        state.Follow(change.Make, change.Sending);
    }

    public void Forget<T>(object key) where T : class => _kept.Remove((typeof(T), key));

    public void ForgetLike<T>(object? shown = null) where T : class
    {
        Type[] alike = ALIKE.FirstOrDefault(types => types.Contains(typeof(T))) ?? [typeof(T)];
        foreach ((Type, object) key in _kept.Where(kept => alike.Contains(kept.Key.Type) && !ReferenceEquals(kept.Value.State, shown)).Select(kept => kept.Key).ToList())
            _kept.Remove(key);
    }

    public void Follow(SentRowChange change, object? shown)
    {
        if (_kept.GetValueOrDefault((typeof(TaskDetail), change.Row.TaskId))?.State != shown)
            Forget<TaskDetail>(change.Row.TaskId);

        foreach (IRowsShown state in _kept.Values.Select(kept => kept.State).Where(state => !ReferenceEquals(state, shown)))
            state.Follow(change);

        SentChange sent = SentChange.Of(change.Sending);
        sent.Follow(() => FollowUndoing(change, sent));
    }

    public Task MakeRowAsync(RowChange change, Func<Task> send)
    {
        SentChange sent = new();
        Follow(new SentRowChange(change, sent.Sending) { Before = FindRow(change.TaskId) }, null);
        return sent.SendAsync(send);
    }

    public TaskRow? FindRow(long taskId) => _kept.Values.OrderByDescending(kept => kept.At).Select(kept => kept.State.FindRow(taskId)).OfType<TaskRow>().FirstOrDefault();

    /// <summary>Shows <paramref name="change" /> as undone in what was read since it was <paramref name="sent" />, once the person undoes it.</summary>
    private void FollowUndoing(SentRowChange change, SentChange sent)
    {
        if (sent.Undoing is not { } undoing || RowChange.UndoingOf(change) is not { } back)
            return;

        SentRowChange undone = new(back, undoing);
        foreach (IRowsShown state in _kept.Values.Select(kept => kept.State).Where(state => !state.Holds(sent)).ToList())
            state.Follow(undone);

        if (Find<TaskDetail>(back.TaskId) is { } task && !task.Holds(sent))
            task.Follow(shown => shown.Following(change.Row.MadeTo(change.Before!), change.Before!), undoing);
    }

    /// <summary>Something kept.</summary>
    /// <param name="State">What was shown.</param>
    /// <param name="At">The clock's timestamp when it was read.</param>
    private sealed record Kept(IRowsShown State, long At);
}
