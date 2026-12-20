namespace Hasana.Domain.Projects;

/// <summary>
///     A Status update owed: the due day of the missed period when late, else today; whether it is late; whether today is a due day still owed; and the
///     day of the latest update or cadence change, or while a late update carried over a cadence change is still owed, its due day.
/// </summary>
public readonly record struct StatusOwing(DateOnly DueDate, bool IsLate, bool IsDueToday, DateOnly Since);
