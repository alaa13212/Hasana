namespace Hasana.Application.Tasks;

/// <summary>The dependents a Date change shifted and those it left in conflict, and the token that undoes it all until it expires; no token when it offers no Undo.</summary>
public readonly record struct DateShiftReadout(IReadOnlyList<ShiftedTask> Shifted, IReadOnlyList<KeptTask> Kept, Guid? UndoToken, DateTimeOffset? UndoExpiresAt);
