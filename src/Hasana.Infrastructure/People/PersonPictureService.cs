using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPictureService(HasanaDbContext db, ICurrentSession session, ICurrentPerson currentPerson, IPersonPictures pictures) : IPersonPictureService
{
    public async Task<IReadOnlyList<ShownPersonPicture>> GetPicturesAsync(CancellationToken cancellationToken) =>
        await db.PersonPictures.Where(PersonPicture.IS_SHOWN).OrderBy(picture => picture.PersonId).Select(ShownPersonPicture.FROM_PICTURE).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PickablePersonPicture>> GetPickableAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        IQueryable<PersonPicture> own = db.PersonPictures.Where(picture => picture.PersonId == personId);
        return await own.Except(own.Where(PersonPicture.IS_SHOWN)).OrderBy(picture => picture.Source).Select(PickablePersonPicture.FROM_PICTURE).ToListAsync(cancellationToken);
    }

    public Task PickAsync(PersonPictureSource source, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            if (!await db.PersonPictures.AnyAsync(picture => picture.PersonId == personId && picture.Source == source, cancellationToken))
                throw new RefusedException(Refusal.UnknownPersonPicture);

            (await db.People.SingleAsync(person => person.Id == personId, cancellationToken)).PickPicture(source);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task UploadAsync(PersonPictureForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return pictures.KeepAsync(new NewPersonPicture(session.RequirePersonId(), PersonPictureSource.Upload, form.Content), cancellationToken);
    }

    public Task RemoveOwnAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, () => pictures.RemoveAsync(personId, cancellationToken));
    }

    public async Task RemoveAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldPeopleForAsync(admin.Id, [personId], cancellationToken);
            if (!await db.People.AnyAsync(person => person.Id == personId, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            await pictures.RemoveAsync(personId, cancellationToken);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
    }
}
