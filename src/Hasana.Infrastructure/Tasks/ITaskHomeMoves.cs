using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Moves tasks between the sections of a project.</summary>
internal interface ITaskHomeMoves
{
    /// <summary>
    ///     Moves the tasks of <paramref name="move" /> within the open change, which holds the project and them, in the same queries however many there are, and records each that moved.
    ///     Refuses with <see cref="Refusal.TaskNotInProject" />, <see cref="Refusal.UnknownSection" /> and <see cref="Refusal.NeighbourNotInSection" />. Rights are the caller's to
    ///     check.
    /// </summary>
    Task MoveTogetherAsync(TaskHomesMove move, CancellationToken cancellationToken);
}
