using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class PersonQueryExtensions
{
    /// <summary>The people who are a Guest and nothing more: a Guest of a team, with no other role in any and no workspace admin.</summary>
    public static IQueryable<Person> OnlyGuests(this HasanaDbContext db) => db.People
        .Where(person => !person.IsWorkspaceAdmin && db.TeamMemberships.Any(membership => membership.PersonId == person.Id)
                                                  && !db.TeamMemberships.Any(membership => membership.PersonId == person.Id && membership.Role != TeamRole.Guest));

    /// <summary>Notes <paramref name="email" /> as the one the sign-in provider last gave for <paramref name="people" />, writing only what changes.</summary>
    public static Task NoteProviderEmailAsync(this IQueryable<Person> people, string email, CancellationToken cancellationToken)
    {
        string normalised = EmailAddress.Normalise(email);
        return people.Where(person => person.ProviderEmail != normalised)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.ProviderEmail, normalised), cancellationToken);
    }

    /// <summary>Notes whether the last provider sign-in of <paramref name="people" /> brought a refresh token, writing only what changes.</summary>
    public static Task NoteRefreshTokenAsync(this IQueryable<Person> people, bool isGiven, CancellationToken cancellationToken) =>
        people.Where(person => person.DidProviderGiveRefreshToken != isGiven)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DidProviderGiveRefreshToken, isGiven), cancellationToken);

    /// <summary>
    ///     Holds the people with <paramref name="personIds" />, no two alike, as <see cref="DbContextExtensions.HoldPeopleSharedAsync" /> does; refuses with
    ///     <see cref="Refusal.UnknownPerson" /> unless each is active.
    /// </summary>
    public static async Task HoldActivePeopleAsync(this HasanaDbContext db, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        if (personIds.Count == 0)
            return;

        await db.HoldPeopleSharedAsync(personIds.ToArray(), cancellationToken);
        await db.RequireActivePeopleAsync(personIds, cancellationToken);
    }

    /// <summary>Which of <paramref name="personIds" /> are the ids of deactivated people.</summary>
    public static Task<List<long>> ReadDeactivatedAsync(this HasanaDbContext db, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken) =>
        db.People.Where(person => personIds.Contains(person.Id) && person.DeactivatedAt != null).Select(person => person.Id).ToListAsync(cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownPerson" /> unless each of <paramref name="personIds" />, no two alike, is the id of an active person.</summary>
    public static async Task RequireActivePeopleAsync(this HasanaDbContext db, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken)
    {
        if (await db.People.CountAsync(person => personIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != personIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);
    }
}
