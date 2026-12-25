using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class PersonQueryExtensions
{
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
}
