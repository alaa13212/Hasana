using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>The kind a deliverable was asked as, as the task shows it.</summary>
public sealed record DeliverableKindSummary(long Id, string Name, DeliverableCarries Carries, DeliverableIcon Icon)
{
    /// <summary>The summary of <paramref name="kind" />.</summary>
    public static DeliverableKindSummary From(DeliverableKind kind) => new(kind.Id, kind.Name, kind.Carries, kind.Icon);

    /// <summary>The summary of the kind <paramref name="offered" /> to a task.</summary>
    public static DeliverableKindSummary From(DeliverableKindView offered) => new(offered.Id, offered.Name, offered.Carries, offered.Icon);
}
