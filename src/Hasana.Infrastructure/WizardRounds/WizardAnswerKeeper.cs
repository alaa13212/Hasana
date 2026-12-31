using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardAnswerKeeper(HasanaDbContext db, ICurrentPerson person, ICurrentSession session, IWizardAsks asks, IExpectedMoves moves, TimeProvider clock) : IWizardAnswerKeeper
{
    public async Task TakeOffAsync(Attachment file, CancellationToken cancellationToken)
    {
        if (file.AddedById != session.RequirePersonId() && !await person.IsWorkspaceAdminAsync(cancellationToken))
            throw new RefusedException(Refusal.WizardAnswersRemovalNotAllowed);

        file.Delete(session.RequirePersonId(), clock.GetUtcNow());
        if (await FindSetAsync(file, cancellationToken) is { } set)
            db.WizardAnswerSets.Remove(set);

        if (file.Answers!.RoundId is { } roundId)
            await asks.AskAgainAsync(new WizardAnswerer(roundId, file.AddedById!.Value), cancellationToken);
    }

    public async Task RestoreAsync(Attachment file, CancellationToken cancellationToken)
    {
        file.Restore();
        WizardAnswersFile answers = file.Answers!;
        if (answers.RoundId is not { } roundId)
            return;

        IQueryable<Attachment> others = db.Attachments.Where(other => other.Answers!.RoundId == roundId && other.AddedById == file.AddedById && other.Id != file.Id);
        foreach (Attachment other in await others.ToListAsync(cancellationToken))
        {
            other.Delete(session.RequirePersonId(), clock.GetUtcNow());
            await moves.TakeBackAsync(other, cancellationToken);
        }

        WizardAnswerSet? set = await FindSetAsync(file, cancellationToken);
        if (set is null)
        {
            set = WizardAnswerSet.Begin(file.TaskId!.Value, new WizardAnswerer(roundId, file.AddedById!.Value));
            db.WizardAnswerSets.Add(set);
        }

        set.BringBack(answers);
    }

    /// <summary>The answers saved by whoever finished <paramref name="file" /> to its round; null when there are none.</summary>
    private Task<WizardAnswerSet?> FindSetAsync(Attachment file, CancellationToken cancellationToken)
    {
        long? roundId = file.Answers!.RoundId;
        return db.WizardAnswerSets.Include(set => set.Answers).SingleOrDefaultAsync(set => set.RoundId == roundId && set.PersonId == file.AddedById, cancellationToken);
    }
}
