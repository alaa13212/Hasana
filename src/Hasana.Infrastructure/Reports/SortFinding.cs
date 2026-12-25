using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>The Review type and Deliverable kind the database finds an item under.</summary>
internal sealed record SortFinding(long ItemId, ReviewKind Kind, string TypeName, string KindName, DeliverableCarries? Carries);
