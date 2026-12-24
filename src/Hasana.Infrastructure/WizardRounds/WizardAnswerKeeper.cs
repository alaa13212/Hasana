using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardAnswerKeeper(HasanaDbContext db, ICurrentPerson person, ICurrentSession session, TimeProvider clock) : IWizardAnswerKeeper
{
    public async Task TakeOffAsync(Attachment file, CancellationToken cancellationToken)
    {
        if (file.AddedById != session.RequirePersonId() && !await person.IsWorkspaceAdminAsync(cancellationToken))
            throw new RefusedException(Refusal.WizardAnswersRemovalNotAllowed);

        file.Delete(session.RequirePersonId(), clock.GetUtcNow());
        if (await FindSetAsync(file, cancellationToken) is { } set)
            db.WizardAnswerSets.Remove(set);
    }

    public async Task RestoreAsync(Attachment file, CancellationToken cancellationToken)
    {
        file.Restore();
        if (await RoundOfAsync(file, cancellationToken) is not { } roundId)
            return;

        IQueryable<Attachment> others = db.Attachments.Where(other => other.Answers!.RoundId == roundId && other.AddedById == file.AddedById && other.Id != file.Id);
        foreach (Attachment other in await others.ToListAsync(cancellationToken))
            other.Delete(session.RequirePersonId(), clock.GetUtcNow());

        WizardAnswerSet? set = await FindSetAsync(file, cancellationToken);
        if (set is null)
        {
            set = new WizardAnswerSet { TaskId = file.TaskId!.Value, RoundId = roundId, PersonId = file.AddedById };
            db.WizardAnswerSets.Add(set);
        }

        set.BringBack(await FindRecordAsync(file, cancellationToken));
    }

    /// <summary>The answers saved by whoever finished <paramref name="file" /> to its round; null when there are none.</summary>
    private async Task<WizardAnswerSet?> FindSetAsync(Attachment file, CancellationToken cancellationToken)
    {
        long? roundId = await RoundOfAsync(file, cancellationToken);
        return await db.WizardAnswerSets.Include(set => set.Answers).SingleOrDefaultAsync(set => set.RoundId == roundId && set.PersonId == file.AddedById, cancellationToken);
    }

    /// <summary>The id of the round <paramref name="file" /> answers; null once that is purged.</summary>
    private async Task<long?> RoundOfAsync(Attachment file, CancellationToken cancellationToken) => (await FindRecordAsync(file, cancellationToken)).RoundId;

    private Task<WizardAnswersFile> FindRecordAsync(Attachment file, CancellationToken cancellationToken) =>
        db.WizardAnswersFiles.IgnoreQueryFilters().SingleAsync(record => record.AttachmentId == file.Id, cancellationToken);
}
