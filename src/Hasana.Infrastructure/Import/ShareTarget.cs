using Hasana.Domain.Import;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Import;

/// <summary>The portfolio or goal being made whose shares are settled.</summary>
internal sealed record ShareTarget
{
    public required ItemVisibility Visibility { get; init; }

    /// <summary>The id of the team it goes to; null for an Organisation goal.</summary>
    public required long? TeamId { get; init; }

    /// <summary>The Asana id of the team it belonged to there; null for a portfolio and for a goal of no team.</summary>
    public string? AsanaTeamGid { get; init; }

    /// <summary>Whether the person with an id may change it by their teams or as a workspace admin.</summary>
    public required Func<long, Task<bool>> CanChangeAsync { get; init; }

    /// <summary>What the report says of someone who could edit it in Asana and may no longer.</summary>
    public required ImportReportKind EditingLost { get; init; }

    /// <summary>What the report says of an Asana team that no longer reads it.</summary>
    public required ImportReportKind TeamDropped { get; init; }

    public required ImportReport Report { get; init; }
}
