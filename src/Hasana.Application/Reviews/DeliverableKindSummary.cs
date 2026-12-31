using System.Text.Json.Serialization;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>The kind a deliverable was asked as, as the task shows it.</summary>
public sealed record DeliverableKindSummary(long Id, string Name, DeliverableCarries Carries, DeliverableIcon Icon)
{
    /// <summary>The host its links must be on; empty for any.</summary>
    public string LinkHost { get; init; } = string.Empty;

    /// <summary>What it carries and on which host.</summary>
    [JsonIgnore]
    public CarriedKind Carried => new(Carries, LinkHost);

    /// <summary>Its name, empty for a built-in one that keeps Hasana's, and what it carries.</summary>
    [JsonIgnore]
    public (string Name, DeliverableCarries Carries) Named => (Name, Carries);

    /// <summary>One whose name is all that is told of it.</summary>
    public static DeliverableKindSummary Unknown(long id, string name) => new(id, name, DeliverableCarries.File, DeliverableIcon.File);

    /// <summary>The summary of <paramref name="kind" />.</summary>
    public static DeliverableKindSummary From(DeliverableKind kind) => new(kind.Id, kind.Name, kind.Carries, kind.Icon) { LinkHost = kind.LinkHost };

    /// <summary>The summary of the kind <paramref name="offered" /> to a task.</summary>
    public static DeliverableKindSummary From(DeliverableKindView offered) => new(offered.Id, offered.Name, offered.Carries, offered.Icon) { LinkHost = offered.LinkHost };
}
