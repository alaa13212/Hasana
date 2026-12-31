using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds the listed tasks on which the reader owes an answer or triage.</summary>
internal interface IReaderMoves
{
    /// <summary>
    ///     The ids of the open tasks among <paramref name="rows" />, all of which the reader may read, on which they owe a verdict, a decision, the answers to a Wizard round or triage,
    ///     in the same queries however many there are.
    /// </summary>
    Task<IReadOnlySet<long>> FindAsync(IEnumerable<TaskRow> rows, CancellationToken cancellationToken);
}
