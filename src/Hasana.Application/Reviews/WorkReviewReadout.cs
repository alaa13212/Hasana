using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What is read beside a task's Work review to show it in its pane: what the caller may do, and its deliverables as they see them, with the Required reviewers who are not asked and whether Approves count in a later round.</summary>
public readonly record struct WorkReviewReadout(WorkReviewRights Rights, IReadOnlyList<DeliverableView> Deliverables, IReadOnlyList<PersonSummary> UnableRequired, bool ShouldCountEarlierApprovals);
