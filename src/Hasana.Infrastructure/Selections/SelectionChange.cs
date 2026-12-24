namespace Hasana.Infrastructure.Selections;

/// <summary>A change of the tasks with <paramref name="TaskIds" />: what refuses it or answers the ids of the tasks it changes, and what it makes of each of those.</summary>
internal sealed record SelectionChange(IReadOnlyList<long> TaskIds, Func<SelectedTasks, Task<IEnumerable<long>>> PickAsync, Func<long, Task> ChangeAsync);
