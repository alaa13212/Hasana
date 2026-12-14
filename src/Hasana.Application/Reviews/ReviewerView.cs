using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A reviewer of a deliverable, with the Approve or objection that counts now, if any.</summary>
/// <param name="IsApprovedBeforeChange">Whether they approved the current round before its attachments last changed, and have not answered since.</param>
public sealed record ReviewerView(PersonSummary Person, Verdict? Standing = null, bool IsFromEarlierRound = false, bool IsRequired = false, bool IsApprovedBeforeChange = false, long? RoutedTeamId = null);
