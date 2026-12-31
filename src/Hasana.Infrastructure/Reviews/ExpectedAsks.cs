using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedAsks(HasanaDbContext db, IExpectedDeliverables expected, IActivityLog activity) : IExpectedAsks
{
    public async Task<IReadOnlyDictionary<DeliverableForm, ExpectedDeliverable>> RequireAskedAsync(TaskItem task, IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        Dictionary<DeliverableForm, ExpectedDeliverable> asked = new();
        long[] ids = forms.Select(form => form.ExpectedId).OfType<long>().ToArray();
        if (ids.Length == 0)
            return asked;

        ExpectedViewer viewer = await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken);
        Dictionary<long, ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Include(item => item.Approver).Include(item => item.ApproverTeam)
            .Where(item => item.TaskId == task.Id && ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        foreach (DeliverableForm form in forms.Where(form => form.ExpectedId is not null))
        {
            if (!items.Remove(form.ExpectedId!.Value, out ExpectedDeliverable? item))
                throw new RefusedException(Refusal.UnknownExpectedDeliverable);

            item.CheckAsk(viewer)?.ToRefusal().Throw();
            if (task.AssigneeId is { } assigneeId && form.ReviewerIds.Contains(assigneeId))
                throw new RefusedException(Refusal.AssigneeNotApprover);

            CarriedValue value = new(form.Link, form.PullRequestUrl);
            (item.Kind is { } kind ? kind.Check(value) : DeliverableKind.CheckPlain(value))?.ToRefusal().Throw();
            (form.Name, form.KindId, form.IsOptional) = (item.GoesBy.Name ?? string.Empty, item.KindId, false);
            asked[form] = item;
        }

        return asked;
    }

    public void Begin(TaskItem task, IEnumerable<(ExpectedDeliverable Item, Deliverable Deliverable)> asked)
    {
        foreach ((ExpectedDeliverable item, Deliverable deliverable) in asked)
        {
            item.Become(deliverable);
            if (!deliverable.IsMirrored && !item.IsApproverAsked(deliverable))
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedApproverReplaced, item.GoesBy) with { Reason = item.Approver?.Name ?? item.ApproverTeam?.Name });
        }
    }

    public async Task RequireListAsync(long taskId, CancellationToken cancellationToken)
    {
        if (!await db.ExpectedDeliverables.AnyAsync(item => item.TaskId == taskId, cancellationToken))
            throw new RefusedException(Refusal.ReviewAlreadyRequested);
    }

    public async Task<IReadOnlySet<long>> ReadDeliverableIdsAsync(long taskId, CancellationToken cancellationToken) =>
        await db.ExpectedDeliverables.Where(item => item.TaskId == taskId && item.DeliverableId != null).Select(item => item.DeliverableId!.Value).ToHashSetAsync(cancellationToken);
}
