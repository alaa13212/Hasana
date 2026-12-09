using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Localisation;

internal sealed class PersonLanguageService(HasanaDbContext db, ICurrentSession session) : IPersonLanguageService
{
    public async Task SaveAsync(Language? language, CancellationToken cancellationToken)
    {
        if (language is null)
            throw new RefusedException(Refusal.UnlistedLanguage);

        await db.People.Where(person => person.Id == session.PersonId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.Language, language), cancellationToken);
    }
}
