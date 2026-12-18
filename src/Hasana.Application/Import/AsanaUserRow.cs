using Hasana.Application.People;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     An Asana user's row of the People table: how they arrive (null when they join an active person, whom nothing is made for), the Hasana person with the same email they join (null when none does) and whether that
///     person is deactivated, and whether the arrival may be changed.
/// </summary>
public sealed record AsanaUserRow(long UserId, string Name, string? Email, bool IsGuest, bool IsActive, PersonArrival? Arrival, PersonSummary? Joins, bool IsJoinedDeactivated, bool CanChoose);
