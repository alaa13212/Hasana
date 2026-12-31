using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class ExpectedDenialExtensions
{
    /// <summary>The <see cref="Refusal" /> that <paramref name="denial" /> stands for.</summary>
    public static Refusal ToRefusal(this ExpectedDenial denial) => denial switch
    {
        ExpectedDenial.ListChangeNotAllowed => Refusal.ExpectedDeliverableChangeNotAllowed,
        ExpectedDenial.TaskChangeNotAllowed => Refusal.ProjectChangeNotAllowed,
        ExpectedDenial.PutBackNotAllowed => Refusal.ExpectedDeliverablePutBackNotAllowed,
        ExpectedDenial.TaskClosed => Refusal.ClosedTaskExpectedNotChanged,
        ExpectedDenial.HandedOver => Refusal.ExpectedDeliverableHandedOver,
        ExpectedDenial.NotNeeded => Refusal.ExpectedDeliverableNotNeeded,
        ExpectedDenial.NeedsReview => Refusal.ExpectedDeliverableNeedsReview,
        ExpectedDenial.InReview => Refusal.ExpectedDeliverableInReview,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };
}
