using Hasana.Application.Push;
using Hasana.Application.Validation;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

internal sealed class PushChoiceService(HasanaDbContext db, IChangeActor actor) : IPushChoiceService
{
    public async Task<IReadOnlyList<PushChoiceView>> GetAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        return PushChoiceView.ListOf(await db.PushChoices.AsNoTracking().Where(choice => choice.PersonId == me).ToListAsync(cancellationToken));
    }

    public async Task SetAsync(PushChoiceForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long me = actor.RequirePersonId();
        await db.ChangeHoldingPersonAsync(me, async () =>
        {
            PushChoice? choice = await db.PushChoices.SingleOrDefaultAsync(kept => kept.PersonId == me && kept.Topic == form.Topic, cancellationToken);
            if (choice is null)
                db.PushChoices.Add(choice = new PushChoice { PersonId = me, Topic = form.Topic });

            choice.IsOn = form.IsOn;
            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
