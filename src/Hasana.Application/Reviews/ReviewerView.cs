using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A reviewer of a deliverable, with the Approve or objection that counts now, if any.</summary>
public sealed record ReviewerView(PersonSummary Person, Verdict? Standing = null, bool IsFromEarlierRound = false, bool IsRequired = false);
