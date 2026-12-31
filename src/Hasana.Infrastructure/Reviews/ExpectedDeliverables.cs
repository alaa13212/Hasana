using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedDeliverables(HasanaDbContext db, ITaskReviews reviews, ITaskReviewers reviewers, IChangeActor actor) : IExpectedDeliverables
{
    public async Task<ExpectedDeliverablesView> ReadAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.AsNoTracking()
            .Include(item => item.Kind).Include(item => item.Approver).Include(item => item.ApproverTeam)
            .Include(item => item.Attachment!.AddedBy)
            .Include(item => item.Deliverable!.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .Include(item => item.Deliverable!.Rounds).ThenInclude(round => round.Verdicts)
            .Include(item => item.Deliverable!.Rounds).ThenInclude(round => round.Asks)
            .Include(item => item.Deliverable!.Reviewers)
            .AsSplitQuery()
            .Where(item => item.TaskId == task.Id)
            .OrderBy(item => item.Id)
            .ToListAsync(cancellationToken);
        List<ExpectedApprover> named = items.Select(item => item.NamedApprover).OfType<ExpectedApprover>().Distinct().ToList();
        return ExpectedDeliverablesView.From(items, new ExpectedReadout(await ReadViewerAsync(task, canChangeTask, cancellationToken), await WorkOutApproversAsync(task, named, cancellationToken)));
    }

    public Task<ExpectedDeliverable?> FindAsync(long taskId, long id, CancellationToken cancellationToken) =>
        db.ExpectedDeliverables.Include(item => item.Kind).SingleOrDefaultAsync(item => item.Id == id && item.TaskId == taskId, cancellationToken);

    public async Task<ExpectedViewer> ReadViewerAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken) =>
        new(actor.PersonId, await MayWriteAsync(task, cancellationToken), canChangeTask, task.IsClosed)
        {
            IsClosedByReview = task.IsClosed && (await reviews.FindAsync(task.Id, cancellationToken))?.IsClosing(task.Status) == true,
            AssigneeId = task.AssigneeId,
        };

    public async Task<IReadOnlyDictionary<ExpectedApprover, ExpectedApproverView>> WorkOutApproversAsync(TaskItem task, IReadOnlyCollection<ExpectedApprover> named, CancellationToken cancellationToken)
    {
        if (named.Count == 0)
            return new Dictionary<ExpectedApprover, ExpectedApproverView>();

        long? askerId = named.Contains(ExpectedApprover.ASKER) ? task.AskerId(await db.CreatorIdsOf(task.Id).FirstOrDefaultAsync(cancellationToken)) : null;
        long[] personIds = named.Select(approver => approver.PersonId).Append(askerId).OfType<long>().Where(id => id != task.AssigneeId).Distinct().ToArray();
        long[] teamIds = named.Select(approver => approver.TeamId).OfType<long>().ToArray();
        List<Person> people = personIds.Length == 0 ? [] : await db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToListAsync(cancellationToken);
        IReadOnlyList<long> unableIds = await reviewers.ReadUnableAsync(task, people, cancellationToken);
        List<Team> teams = teamIds.Length == 0 ? [] : await db.Teams.AsNoTracking().InUse().Where(team => teamIds.Contains(team.Id)).ToListAsync(cancellationToken);
        Dictionary<ExpectedApprover, ExpectedApproverView> able = people.Where(person => !unableIds.Contains(person.Id)).Select(person => ExpectedApproverView.From(PersonSummary.From(person)))
            .Concat(teams.Select(team => ExpectedApproverView.From(TeamSummary.From(team)))).ToDictionary(view => view.Who);
        if (askerId is { } personId && able.TryGetValue(ExpectedApprover.Person(personId), out ExpectedApproverView? asker))
            able[ExpectedApprover.ASKER] = asker;

        return named.Where(able.ContainsKey).ToDictionary(approver => approver, approver => able[approver]);
    }

    public async Task<IReadOnlySet<long>> ReadFixedAttachmentIdsAsync(TaskItem task, CancellationToken cancellationToken) =>
        ExpectedDeliverable.CheckLoseWork(task) is null
            ? new HashSet<long>()
            : await db.ExpectedDeliverables.Where(item => item.TaskId == task.Id && item.AttachmentId != null).Select(item => item.AttachmentId!.Value).ToHashSetAsync(cancellationToken);

    public async Task<IReadOnlySet<long>> ReadAskingPersonIdsAsync(TaskItem task, CancellationToken cancellationToken) =>
        (await ReadAskingPersonIdsAsync([task], cancellationToken))[task.Id];

    public async Task<IReadOnlyDictionary<long, IReadOnlySet<long>>> ReadAskingPersonIdsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        if (tasks.Count == 0)
            return new Dictionary<long, IReadOnlySet<long>>();

        long[] taskIds = tasks.Select(task => task.Id).ToArray();
        ILookup<long, HandOff> handOffs = (await db.HandOffsOf(taskIds).ToListAsync(cancellationToken)).ToLookup(handOff => handOff.TaskId);
        ILookup<long, long?> creatorIds = (await db.CreationsOf(taskIds).OrderBy(entry => entry.Id).Select(entry => new { entry.TaskId, entry.ActorId }).ToListAsync(cancellationToken)).ToLookup(entry => entry.TaskId, entry => entry.ActorId);
        return tasks.ToDictionary(task => task.Id, task => task.AskingPersonIds(handOffs[task.Id].ToList(), creatorIds[task.Id].FirstOrDefault()));
    }

    public async Task<ILookup<long, ExpectedDeliverableName>> ReadMissingAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken) =>
        (await db.ExpectedDeliverables.AsNoTracking().Include(item => item.Kind).Where(ExpectedProgress.IS_MISSING).Where(item => taskIds.Contains(item.TaskId)).OrderBy(item => item.Id).ToListAsync(cancellationToken))
        .ToLookup(item => item.TaskId, item => item.GoesBy);

    /// <summary>Whether the caller is of the asking side of <paramref name="task" />, or dispatches the work of its team.</summary>
    private async Task<bool> MayWriteAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (actor.PersonId is not { } personId)
            return false;

        if ((await actor.RightsInAsync(task.AssigningTeamId, cancellationToken)).Has(TeamRight.Dispatch))
            return true;

        return (await ReadAskingPersonIdsAsync(task, cancellationToken)).Contains(personId);
    }
}
