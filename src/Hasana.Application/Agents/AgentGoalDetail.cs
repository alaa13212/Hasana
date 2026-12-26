using Hasana.Application.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A goal as an agent reads it, with how far it is, what it is connected to and its Status updates.</summary>
public sealed record AgentGoalDetail
{
    public required AgentGoal Goal { get; init; }

    /// <summary>The Goal owner; null for none.</summary>
    public required AgentNamed? Owner { get; init; }

    /// <summary>Whether the goal is open past its period.</summary>
    public required bool IsOverdue { get; init; }

    /// <summary>Who may read the goal.</summary>
    public required ItemVisibility Visibility { get; init; }

    /// <summary>The goal's Goal members, by name.</summary>
    public required IReadOnlyList<AgentNamed> Members { get; init; }

    /// <summary>The description as Markdown, each Mention a link named as for a task.</summary>
    public required string Description { get; init; }

    public required AgentGoalProgress Progress { get; init; }

    /// <summary>The goals under it that the agent's person may read, in the order they were connected.</summary>
    public required IReadOnlyList<ConnectedGoalRow> Subgoals { get; init; }

    /// <summary>The projects and portfolios connected to it that the agent's person may read, in the order they were connected.</summary>
    public required IReadOnlyList<ConnectedWorkRow> Work { get; init; }

    /// <summary>The goals it sits under that the agent's person may read, by name.</summary>
    public required IReadOnlyList<AgentGoal> Parents { get; init; }

    /// <summary>The goals under it, and the projects and portfolios connected to it, that the agent's person may not read.</summary>
    public required IReadOnlyList<AgentHiddenItems> HiddenItems { get; init; }

    /// <summary>How often the goal owes a Status update while it is open.</summary>
    public required StatusCadence StatusCadence { get; init; }

    /// <summary>The latest Status update; null for none.</summary>
    public required AgentGoalStatusUpdate? LatestStatusUpdate { get; init; }

    /// <summary>The Status updates before the latest, newest first; <c>get_goal</c> reads one in full by its id.</summary>
    public required IReadOnlyList<GoalStatusUpdateSummary> EarlierStatusUpdates { get; init; }

    /// <summary>The Status update asked for by id; null when none was.</summary>
    public required AgentGoalStatusUpdate? RequestedStatusUpdate { get; init; }

    /// <summary>The goal of <paramref name="detail" /> with what <paramref name="readout" /> holds.</summary>
    public static AgentGoalDetail From(GoalDetail detail, AgentGoalReadout readout) => new()
    {
        Goal = AgentGoal.From(detail),
        Owner = detail.Owner is { } owner ? new AgentNamed(owner.Id, owner.Name) : null,
        IsOverdue = detail.IsOverdue,
        Visibility = detail.Visibility,
        Members = detail.Members.Select(member => new AgentNamed(member.Id, member.Name)).ToList(),
        Description = readout.Description,
        Progress = AgentGoalProgress.From(readout.Progress),
        Subgoals = readout.Connections.Subgoals,
        Work = readout.Connections.Work,
        Parents = readout.Connections.Parents.Select(AgentGoal.From).ToList(),
        HiddenItems = readout.HiddenItems,
        StatusCadence = detail.StatusCadence,
        LatestStatusUpdate = readout.LatestStatusUpdate,
        EarlierStatusUpdates = readout.EarlierStatusUpdates,
        RequestedStatusUpdate = readout.RequestedStatusUpdate,
    };
}
