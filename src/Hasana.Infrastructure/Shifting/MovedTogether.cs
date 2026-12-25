using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>What moves of several tasks' dates made as one action did.</summary>
/// <param name="Changes">What moved on each task, in the order of the moves, without the shifts.</param> <param name="Shifts">The dependents they shifted and kept.</param>
internal sealed record MovedTogether(IReadOnlyList<DateChangeResult> Changes, ShiftList Shifts);
