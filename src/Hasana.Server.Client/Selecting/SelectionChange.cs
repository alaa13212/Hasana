using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Selecting;

/// <summary>What a change of a Selection makes of the page it is on: of each of its rows, or of where they stand.</summary>
public sealed record SelectionChange(IReadOnlyList<RowChange> Rows)
{
    /// <summary>The section the tasks go into; null for a change of the rows alone.</summary>
    public SelectionMoveForm? Move { get; private init; }

    /// <summary>What <paramref name="make" /> makes of the row of each task with <paramref name="taskIds" />.</summary>
    public static SelectionChange Of(IEnumerable<long> taskIds, Func<TaskRow, TaskRow> make) => new(taskIds.Select(id => new RowChange(id, make)).ToList());

    /// <summary>The tasks with <paramref name="taskIds" /> leaving the page.</summary>
    public static SelectionChange RemovalOf(IEnumerable<long> taskIds) => new(taskIds.Select(RowChange.RemovalOf).ToList());

    /// <summary>The tasks with <paramref name="taskIds" /> going into the section with <paramref name="sectionId" />, or into none.</summary>
    public static SelectionChange MoveOf(IEnumerable<long> taskIds, long? sectionId) => new([]) { Move = new SelectionMoveForm { TaskIds = [.. taskIds], SectionId = sectionId } };

    /// <summary><paramref name="shown" /> with <paramref name="make" /> run with the change of each row.</summary>
    public T MadeTo<T>(T shown, Func<T, RowChange, T> make) => Rows.Aggregate(shown, make);
}
