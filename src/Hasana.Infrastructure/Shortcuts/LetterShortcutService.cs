using Hasana.Application.Shortcuts;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shortcuts;

internal sealed class LetterShortcutService(HasanaDbContext db, ICurrentSession session) : ILetterShortcutService
{
    public Task SaveAsync(bool isOn, CancellationToken cancellationToken) =>
        db.People.Where(person => person.Id == session.PersonId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.HasLetterShortcuts, isOn), cancellationToken);
}
