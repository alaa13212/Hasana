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

    /// <summary>
    ///     Lists the task of <paramref name="listing" /> in its project at the end of its section, within the open change, which holds both, and records it. A task the project lists
    ///     already moves to that section, and stays where it is when none is named. Rights are the caller's to check.
    /// </summary>
    Task ListAsync(SectionListing listing, CancellationToken cancellationToken);
}
