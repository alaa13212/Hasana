using Hasana.Application.Inbox;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeChoiceService(HasanaDbContext db, IChangeActor actor) : INoticeChoiceService
{
    public async Task<IReadOnlyList<NoticeChoiceView>> GetAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        return NoticeChoiceView.ListOf(await db.NoticeChoices.AsNoTracking().Where(choice => choice.PersonId == me).ToListAsync(cancellationToken),
            await db.SlackConnections.AnyAsync(cancellationToken));
    }

    public async Task SetAsync(NoticeChoiceForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long me = actor.RequirePersonId();
        await db.ChangeHoldingPersonAsync(me, async () =>
        {
            NoticeChoice? choice = await db.NoticeChoices.SingleOrDefaultAsync(kept => kept.PersonId == me && kept.Channel == form.Channel && kept.Topic == form.Topic, cancellationToken);
            if (choice is null)
                db.NoticeChoices.Add(choice = new NoticeChoice { PersonId = me, Channel = form.Channel, Topic = form.Topic });

            choice.IsOn = form.IsOn;
            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
