using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class SenderLimit(HasanaDbContext db, IChangeActor actor, TimeProvider clock) : ISenderLimit
{
    public async Task RequirePlaceAsync(long formId, CancellationToken cancellationToken)
    {
        long senderId = actor.RequirePersonId();
        DateTimeOffset since = clock.GetUtcNow() - CountedSending.LIMITED_OVER;
        if (await db.CountedSendings.CountAsync(sending => sending.FormId == formId && sending.PersonId == senderId && sending.At > since, cancellationToken) >= CountedSending.MAX_PER_PERSON)
            throw new RefusedException(Refusal.FormSentTooOften);
    }

    public async Task CountAsync(Form form, CancellationToken cancellationToken)
    {
        await RequirePlaceAsync(form.Id, cancellationToken);
        db.CountedSendings.Add(new CountedSending { FormId = form.Id, PersonId = actor.RequirePersonId(), At = clock.GetUtcNow() });
    }
}
