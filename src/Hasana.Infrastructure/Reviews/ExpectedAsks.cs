using Hasana.Application.People;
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

internal sealed class ExpectedAsks(HasanaDbContext db, IExpectedDeliverables expected, ITaskReviewers reviewers, IActivityLog activity) : IExpectedAsks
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

    public async Task BeginAsync(TaskItem task, IReadOnlyList<(ExpectedDeliverable Item, Deliverable Deliverable)> asked, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<ExpectedDeliverable, ExpectedApproverView> approvers = await FindApproversAsync(task, asked.Select(pair => pair.Item).ToList(), cancellationToken);
        foreach ((ExpectedDeliverable item, Deliverable deliverable) in asked)
        {
            if ((approvers.GetValueOrDefault(item) ?? ExpectedApproverView.Of(item)) is { Name.Length: > 0 } approver && !ExpectedDeliverable.IsAsked(approver.Who, deliverable))
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedApproverReplaced, item.GoesBy) with { Reason = approver.Name });
        }
    }

    public async Task<IReadOnlyDictionary<ExpectedDeliverable, ExpectedApproverView>> FindApproversAsync(TaskItem task, IReadOnlyCollection<ExpectedDeliverable> items, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<ExpectedApprover, ExpectedApproverView> now = await expected.WorkOutApproversAsync(task, items.Select(item => item.NamedApprover).OfType<ExpectedApprover>().Distinct().ToList(), cancellationToken);
        return items.Where(item => item.NamedApprover is { } named && now.ContainsKey(named)).ToDictionary(item => item, item => now[item.NamedApprover!.Value]);
    }

    public async Task<RoundSeats> FindSeatsAgainAsync(ReviewedTask reviewed, Deliverable deliverable, CancellationToken cancellationToken) =>
        reviewed.Reviews.ExpectedAs(deliverable) is { } item && (await FindApproversAsync(reviewed.Task, [item], cancellationToken)).GetValueOrDefault(item)?.Who is { } approver && !ExpectedDeliverable.IsAsked(approver, deliverable)
            ? new RoundSeats(approver.PersonId is { } personId ? [personId] : [], approver.TeamId, [])
            : new RoundSeats(deliverable.Reviewers.Select(reviewer => reviewer.PersonId).ToList(), deliverable.TeamId, deliverable.Reviewers.Select(reviewer => reviewer.TeamId).OfType<long>().ToList());

    public async Task<SeatedAgain> SeatAgainAsync(AskingAgain asking, RoundSeats seats, CancellationToken cancellationToken)
    {
        (ReviewedTask reviewed, Deliverable deliverable, long authorId) = asking;
        IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(reviewed.Task, cancellationToken);
        IReadOnlyList<long> required = deliverable.IsOptional || deliverable.PullRequest is not null
            ? []
            : (await reviewers.ReadRequirementAsync(reviewed.Task, cancellationToken)).SeatsOn(deliverable, asking.Work.OwnersWith(authorId));
        return new SeatedAgain(seats.PersonIds.Where(id => eligible.Any(person => person.Id == id)).Union(required).ToList(), required, seats.TeamId);
    }

    public async Task<bool> HasSomebodyToAskAgainAsync(AskingAgain asking, CancellationToken cancellationToken)
    {
        if (asking.Deliverable.IsMirrored)
            return true;

        RoundSeats seats = await FindSeatsAgainAsync(asking.Reviewed, asking.Deliverable, cancellationToken);
        if (asking.Work.OwnersWith(asking.AuthorId).Intersect(seats.PersonIds).Any())
            return false;

        long[] teamIds = seats.AllTeamIds.ToArray();
        if (teamIds.Length > 0 && await db.Teams.InUse().CountAsync(team => teamIds.Contains(team.Id), cancellationToken) < teamIds.Length)
            return false;

        return (await SeatAgainAsync(asking, seats, cancellationToken)).Count > 0;
    }
}
