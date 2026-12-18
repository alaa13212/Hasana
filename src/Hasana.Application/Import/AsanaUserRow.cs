using Hasana.Application.People;
using Hasana.Domain.Import;
using Hasana.Domain.People;

namespace Hasana.Application.Import;

/// <summary>
///     An Asana user's row of the People table: how they arrive (null when they join an active person, whom nothing is made for), the Hasana person with the same email they join (null when none does) and whether that
///     person is deactivated, and whether the arrival may be changed.
/// </summary>
public sealed record AsanaUserRow(long UserId, string Name, string? Email, bool IsGuest, bool IsActive, PersonArrival? Arrival, PersonSummary? Joins, bool IsJoinedDeactivated, bool CanChoose)
{
    /// <summary>The row of an Asana user and the active or deactivated person with the same email, if any.</summary>
    public static AsanaUserRow From(AsanaUser user, Person? person) =>
        new(user.Id, user.Name, user.Email, user.IsGuest, user.IsActive, ArrivalOf(user, person), person is null ? null : PersonSummary.From(person), person?.IsDeactivated ?? false,
            person is null && !user.IsArrivalFixed);

    private static PersonArrival? ArrivalOf(AsanaUser user, Person? person) => person switch
    {
        null => user.Arrival,
        { IsDeactivated: true } => PersonArrival.Deactivated,
        _ => null,
    };
}
