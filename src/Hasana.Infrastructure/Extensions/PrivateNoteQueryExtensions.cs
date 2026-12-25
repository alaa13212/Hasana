using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.PrivateNotes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class PrivateNoteQueryExtensions
{
    /// <summary>The Private notes the caller of <paramref name="session" /> keeps; refuses an agent with <see cref="Refusal.UnknownPrivateNote" />.</summary>
    public static IQueryable<PrivateNote> OwnPrivateNotes(this HasanaDbContext db, ICurrentSession session)
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.UnknownPrivateNote);

        long personId = session.RequirePersonId();
        return db.PrivateNotes.Where(note => note.PersonId == personId);
    }

    /// <summary>The one of <paramref name="notes" /> with <paramref name="noteId" />; refuses with <see cref="Refusal.UnknownPrivateNote" /> when there is none.</summary>
    public static async Task<PrivateNote> RequireAsync(this IQueryable<PrivateNote> notes, long noteId, CancellationToken cancellationToken) =>
        await notes.SingleOrDefaultAsync(note => note.Id == noteId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPrivateNote);
}
