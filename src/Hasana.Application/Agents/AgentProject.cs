using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>
///     A project as an agent reads it. <c>Description</c> is the Overview text as Markdown, each Mention a link named as for a task;
///     <c>update_project</c> sends it back as the one it replaces. <c>Owner</c> is the Project owner, null for none.
/// </summary>
public sealed record AgentProject(long Id, string Name, string TeamName, ItemVisibility Visibility, string Description, bool CanEdit, AgentNamed? Owner)
{
    /// <summary>The project's sections in order, empty ones too; <c>change_sections</c> names them by id.</summary>
    public IReadOnlyList<AgentNamed> Sections { get; init; } = [];

    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>Whether the project is archived.</summary>
    public bool IsArchived { get; init; }

    /// <summary>How the project's tasks move when a task they wait on moves later.</summary>
    public ShiftMode ShiftMode { get; init; }

    /// <summary>The Backlog health of a Backlog; null for a Delivery project.</summary>
    public BacklogHealth? BacklogHealth { get; init; }

    /// <summary>A Delivery project's start date, Target finish, first Target finish and whether it is late; null for a Backlog.</summary>
    public ProjectDates? Dates { get; init; }

    /// <summary>A Delivery project's Milestones as its Overview shows them; null for a Backlog.</summary>
    public ProjectMilestones? Milestones { get; init; }

    /// <summary>How often a Delivery project owes a Status update, which agents only read; null for a Backlog.</summary>
    public StatusCadence? StatusCadence { get; init; }

    /// <summary>How a Delivery project is going; null before its first Status update, while <see cref="HasNoStatusSinceReopening" /> and for a Backlog.</summary>
    public StatusUpdateValue? Status { get; init; }

    /// <summary>Whether the project is open though its latest Status update is a Complete one, which leaves it without a status until the next.</summary>
    public bool HasNoStatusSinceReopening { get; init; }

    /// <summary>Whether a Status update is past its due day.</summary>
    public bool IsStatusLate { get; init; }

    /// <summary>The latest Status update; null for none.</summary>
    public AgentStatusUpdate? LatestStatusUpdate { get; init; }

    /// <summary>The Status updates before the latest, newest first; <c>get_project</c> reads one in full by its id.</summary>
    public IReadOnlyList<StatusUpdateSummary> EarlierStatusUpdates { get; init; } = [];

    /// <summary>The Status update asked for by id; null when none was.</summary>
    public AgentStatusUpdate? RequestedStatusUpdate { get; init; }

    /// <summary>The portfolios listing the project that the agent's person may read, by name.</summary>
    public IReadOnlyList<AgentNamed> Portfolios { get; init; } = [];

    /// <summary>The goals the project is connected to that the agent's person may read, each with how far it is, the period that ends first leading, then by name.</summary>
    public IReadOnlyList<GoalRow> Goals { get; init; } = [];
}
