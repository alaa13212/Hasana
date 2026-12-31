using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What the asking side does to the Expected deliverables of one task: the items just added to the database context, those whose values it changed and those to take off.</summary>
internal sealed record ExpectedListEdit(IReadOnlyList<ExpectedDeliverable> Added, IReadOnlyList<ExpectedDeliverable> Changed, IReadOnlyList<ExpectedDeliverable> Removed);
