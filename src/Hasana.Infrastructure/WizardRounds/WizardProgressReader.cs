using Hasana.Application.SignIn;
using Hasana.Application.WizardRounds;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.WizardRounds;

internal sealed class WizardProgressReader(HasanaDbContext db, ITaskReaders readers, ICurrentSession session) : IWizardProgressReader
{
    public async Task<ILookup<long, WizardProgress>> ReadAsync(long taskId, long[] roundIds, CancellationToken cancellationToken)
    {
        List<WizardAnswerSet> begun = await db.WizardAnswerSets.AsNoTracking().Include(set => set.Person)
            .Where(set => roundIds.Contains(set.RoundId) && (set.Answers.Any() || set.FinishedRevision != null))
            .OrderBy(set => set.Id).ToListAsync(cancellationToken);
        Dictionary<WizardAnswerer, WizardAnswerSet> setOf = begun.ToDictionary(AnswererOf);
        Dictionary<WizardAnswerer, WizardAnswersFile> fileOf = (await db.FinishedWizardFiles(roundIds).ToListAsync(cancellationToken))
            .ToDictionary(file => new WizardAnswerer(file.RoundId!.Value, file.Attachment.AddedById!.Value));
        List<WizardAnswerSet> asked = (await ReadAskedAsync(taskId, roundIds, cancellationToken)).Select(ask => setOf.GetValueOrDefault(AnswererOf(ask)) ?? ask).ToList();
        HashSet<WizardAnswerer> askedOf = asked.Select(AnswererOf).ToHashSet();
        return asked.Concat(begun.Where(set => !askedOf.Contains(AnswererOf(set)))).ToLookup(set => set.RoundId, ProgressOf);

        WizardProgress ProgressOf(WizardAnswerSet set)
        {
            WizardAnswersFile? file = fileOf.GetValueOrDefault(AnswererOf(set));
            WizardProgress progress = set.PersonId == session.RequirePersonId() ? WizardProgress.OfMine(set, file) : WizardProgress.Of(set, file);
            return progress.Begun(setOf.ContainsKey(AnswererOf(set))).Asked(askedOf.Contains(AnswererOf(set)));
        }
    }

    private static WizardAnswerer AnswererOf(WizardAnswerSet set) => new(set.RoundId, set.PersonId);

    /// <summary>An empty set of answers for each active person who is asked and may read the task, by name.</summary>
    private async Task<IReadOnlyList<WizardAnswerSet>> ReadAskedAsync(long taskId, long[] roundIds, CancellationToken cancellationToken)
    {
        List<WizardAnswerSet> asked = await db.WizardAsks.AsNoTracking().Where(ask => roundIds.Contains(ask.RoundId) && ask.Person.DeactivatedAt == null)
            .OrderBy(ask => ask.Person.Name).ThenBy(ask => ask.PersonId)
            .Select(ask => new WizardAnswerSet { TaskId = ask.TaskId, RoundId = ask.RoundId, PersonId = ask.PersonId, Person = ask.Person })
            .ToListAsync(cancellationToken);
        IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(asked.Select(ask => ask.PersonId).Distinct().ToArray(), taskId, cancellationToken);
        return asked.Where(ask => !outsiders.Contains(ask.PersonId)).ToList();
    }
}
