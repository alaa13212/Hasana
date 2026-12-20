using Hasana.Infrastructure.Teams;

namespace Hasana.Infrastructure.Projects;

/// <summary>Clears the Project owners that departures take out of the people who work on the owning team's projects.</summary>
internal interface IDepartedOwners
{
    /// <summary>
    ///     Within the open change that saves <paramref name="departures" />, clears the owner of every project whose owner they take
    ///     out, and of every project a person in <paramref name="deactivatedIds" /> owns, and records it.
    /// </summary>
    Task ClearAsync(IReadOnlyList<Departure> departures, IReadOnlyList<long> deactivatedIds, CancellationToken cancellationToken);
}
