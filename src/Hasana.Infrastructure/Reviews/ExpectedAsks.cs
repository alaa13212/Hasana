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
    public async Task<IReadOnlyList<AskedDeliverable>> RequireAskedAsync(TaskItem task, IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        long[] ids = forms.Select(form => form.ExpectedId).OfType<long>().ToArray();
        if (ids.Length == 0)
            return forms.Select(form => new AskedDeliverable(form)).ToList();

        ExpectedViewer viewer = await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken);
        Dictionary<long, ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Include(item => item.Approver).Include(item => item.ApproverTeam)
            .Where(item => item.TaskId == task.Id && ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        List<AskedDeliverable> asked = new();
        foreach (DeliverableForm form in forms)
        {
            if (form.ExpectedId is not { } id)
            {
                asked.Add(new AskedDeliverable(form));
                continue;
            }

            if (!items.Remove(id, out ExpectedDeliverable? item))
                throw new RefusedException(Refusal.UnknownExpectedDeliverable);

            item.CheckAsk(viewer)?.ToRefusal().Throw();
            if (task.AssigneeId is { } assigneeId && form.ReviewerIds.Contains(assigneeId))
                throw new RefusedException(Refusal.AssigneeNotApprover);

            CarriedValue value = new(form.Link, form.PullRequestUrl);
            (item.Kind is { } kind ? kind.Check(value) : DeliverableKind.CheckPlain(value))?.ToRefusal().Throw();
            asked.Add(new AskedDeliverable(form, item));
        }

        return asked;
    }

    public void Begin(TaskItem task, IEnumerable<(ExpectedDeliverable Item, Deliverable Deliverable)> asked)
    {
        foreach ((ExpectedDeliverable item, Deliverable deliverable) in asked)
        {
            item.Ask(deliverable);
            if (!item.IsApproverAsked(deliverable))
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedApproverReplaced, item.GoesBy) with { Reason = item.Approver?.Name ?? item.ApproverTeam?.Name });
        }
    }
}
