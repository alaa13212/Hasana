using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What the Expected deliverables of a task show besides what they hold: what <paramref name="Viewer" /> may do, and who each named approver would be were the work handed over now.</summary>
/// <param name="ApproversNow">Those named by <see cref="ExpectedDeliverableBase.NamedApprover" /> who can be worked out.</param>
public sealed record ExpectedReadout(ExpectedViewer Viewer, IReadOnlyDictionary<ExpectedApprover, ExpectedApproverView> ApproversNow)
{
    /// <summary>Who would approve <paramref name="expected" /> now; null for nobody, and when whoever hands it over has to name somebody.</summary>
    public ExpectedApproverView? ApproverNowOf(ExpectedDeliverable expected) => expected.NamedApprover is { } named ? ApproversNow.GetValueOrDefault(named) : null;
}
