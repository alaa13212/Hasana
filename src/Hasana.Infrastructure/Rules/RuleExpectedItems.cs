using Hasana.Application.Rules;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleExpectedItems(HasanaDbContext db, IWorkChanges changes, IExpectedDeliverables expected, IExpectedMoves moves) : IRuleExpectedItems
{
    public async Task<RuleRunNote?> AddAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        RuleRunNote? note = null;
        await changes.ChangeTaskAsync(deed.TaskId, async task =>
        {
            (await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken)).CheckOpen()?.ToRefusal().Throw();
            RuleExpected wanted = deed.Effect.Expected!;
            ExpectedList list = await ReadAsync((task.Id, task.Project.TeamId), wanted.Items, cancellationToken);
            ExpectedAdditions additions = list.AdditionsOf(wanted.Items);
            List<ExpectedDeliverable> added = additions.Added
                .Select(values => new ExpectedDeliverable { Task = task, Values = values, Kind = values.KindId is { } kindId ? list.Kinds.GetValueOrDefault(kindId) : null }).ToList();
            db.ExpectedDeliverables.AddRange(added);
            await moves.AddAsync(added, cancellationToken);
            note = additions.HasLeftOut ? RuleRunNote.ExpectedLimitReached : null;
        }, cancellationToken);
        return note;
    }

    public async Task<IReadOnlyList<RuleTrialAddition>> TryAsync(long taskId, IReadOnlyList<(int Position, RuleExpected Expected)> actions, CancellationToken cancellationToken)
    {
        if (actions.Count == 0)
            return [];

        TaskItem task = await db.Tasks.AsNoTracking().Include(item => item.Project).SingleAsync(item => item.Id == taskId, cancellationToken);
        if ((await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken)).CheckOpen()?.ToRefusal() is { } refusal)
            return actions.Select(action => RuleTrialAddition.Skipped(action.Position, refusal)).ToList();

        ExpectedList list = await ReadAsync((task.Id, task.Project.TeamId), actions.SelectMany(action => action.Expected.Items), cancellationToken);
        List<RuleTrialAddition> tried = [];
        foreach ((int position, RuleExpected wanted) in actions)
        {
            ExpectedAdditions additions = list.AdditionsOf(wanted.Items);
            list = list with { Items = [.. list.Items, .. additions.Added] };
            tried.Add(RuleTrialAddition.Of(position, (additions.Added.Select(list.NameOf).ToList(), additions.HasLeftOut)));
        }

        return tried;
    }

    /// <summary>Reads what the task <paramref name="place" /> names, in a project of its team, expects already, and the kinds that count for that and for <paramref name="wanted" />.</summary>
    private async Task<ExpectedList> ReadAsync((long TaskId, long TeamId) place, IEnumerable<ExpectedDeliverableValues> wanted, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverableValues> held = (await db.ExpectedDeliverables.AsNoTracking().Where(item => item.TaskId == place.TaskId).ToListAsync(cancellationToken)).Select(item => item.Values).ToList();
        List<long?> namedIds = held.Concat(wanted).Select(item => item.KindId).ToList();
        IReadOnlyDictionary<long, long> countingIds = await db.ReadCountingKindIdsAsync(namedIds, place.TeamId, cancellationToken);
        long[] kindIds = namedIds.OfType<long>().Select(id => countingIds.GetValueOrDefault(id, id)).Distinct().ToArray();
        Dictionary<long, DeliverableKind> kinds = kindIds.Length == 0 ? [] : await db.DeliverableKinds.Where(kind => kindIds.Contains(kind.Id)).ToDictionaryAsync(kind => kind.Id, cancellationToken);
        return new ExpectedList(held, kinds, countingIds);
    }
}
