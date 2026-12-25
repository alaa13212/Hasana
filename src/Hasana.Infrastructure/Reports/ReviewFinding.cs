using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>The Review type and Deliverable kind the database finds an item under. The names are null for none, <paramref name="TypeName" /> once the deliverable an ask was for is gone.</summary>
internal sealed record ReviewFinding(long ItemId, ReviewKind Kind, string? TypeName, string? KindName, DeliverableCarries? Carries);
