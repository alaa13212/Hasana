using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>What a project's status and Status cadence are read from: its own columns and its latest Status update.</summary>
internal sealed class StatusRow
{
    public long Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>The Status cadence the project owes updates by; off for one that is a Backlog, completed or archived.</summary>
    public StatusCadence Cadence { get; init; }

    public DateTimeOffset CadenceSetAt { get; init; }

    /// <summary>The due day of a late update a cadence change carried over; null for none.</summary>
    public DateOnly? LateCarriedFor { get; init; }

    /// <summary>The due day the last reminder was sent for; null for none.</summary>
    public DateOnly? RemindedFor { get; init; }

    /// <summary>The due day the last late notice was sent for; null for none.</summary>
    public DateOnly? LateToldFor { get; init; }

    /// <summary>When the latest Status update was posted; null for none.</summary>
    public DateTimeOffset? LatestPostedAt { get; init; }

    /// <summary>The status the latest Status update gave; null for none.</summary>
    public StatusUpdateValue? LatestValue { get; init; }

    /// <summary>Whether the latest Status update gives the project a status; false for none.</summary>
    public bool IsGivenStatus { get; init; }

    /// <summary>Whether the latest Status update came from Asana; false for none.</summary>
    public bool IsLatestImported { get; init; }

    /// <summary>Whether the project was ever reopened in Hasana.</summary>
    public bool IsReopened { get; init; }
}
