using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class SenderLimit(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : ISenderLimit
{
    public async Task CountAsync(Form form, CancellationToken cancellationToken)
    {
        long senderId = actor.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset since = now - CountedSending.LIMITED_OVER;
        if (await db.CountedSendings.CountAsync(sending => sending.FormId == form.Id && sending.PersonId == senderId && sending.At > since, cancellationToken) >= CountedSending.MAX_PER_PERSON)
            throw new RefusedException(Refusal.FormSentTooOften);

        db.CountedSendings.Add(new CountedSending { FormId = form.Id, PersonId = senderId, At = now });
    }
}
