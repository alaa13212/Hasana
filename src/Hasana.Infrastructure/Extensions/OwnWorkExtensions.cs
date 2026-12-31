using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Refuses to have people approve their own work.</summary>
internal static class OwnWorkExtensions
{
    /// <summary>Refuses when the assignee whose own <paramref name="work" /> it is is among <paramref name="personIds" />, who are asked to approve it.</summary>
    public static void RequireOthers(this OwnWork work, IReadOnlyCollection<long> personIds)
    {
        if (work.OwningAssigneeId is { } assigneeId && personIds.Contains(assigneeId))
            throw new RefusedException(Refusal.AssigneeNotApprover);
    }
}
