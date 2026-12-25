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
}
