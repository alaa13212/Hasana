using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Extensions;

/// <summary>The rules a project's start date and Target finish keep.</summary>
internal static class ProjectDateExtensions
{
    /// <summary>Refuses with <see cref="Refusal.ProjectDatesNeedDeliveryProject" /> unless projects of <paramref name="kind" /> have dates.</summary>
    public static void RequireDates(this ProjectKind kind)
    {
        if (kind != ProjectKind.Delivery)
            throw new RefusedException(Refusal.ProjectDatesNeedDeliveryProject);
    }

    /// <summary>Refuses with <see cref="Refusal.ProjectStartAfterTargetFinish" /> when <paramref name="start" /> is after <paramref name="targetFinish" />.</summary>
    public static void RequireNotAfter(this DateOnly? start, DateOnly? targetFinish)
    {
        if (start > targetFinish)
            throw new RefusedException(Refusal.ProjectStartAfterTargetFinish);
    }
}
