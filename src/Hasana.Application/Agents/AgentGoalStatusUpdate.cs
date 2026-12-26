using Hasana.Application.Goals;
using Hasana.Domain.Goals;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A goal's Status update as an agent reads it: its two parts as Markdown, how far the goal was, whether it closed the goal, and its Likes.</summary>
public sealed record AgentGoalStatusUpdate(GoalStatusUpdateSummary Summary, string CurrentProgress, string NextSteps, GoalStanding? Progress, bool IsClosing, AgentLikes? Likes)
{
    /// <summary>The update <paramref name="view" /> shows, its parts reading as <paramref name="texts" />.</summary>
    public static AgentGoalStatusUpdate From(GoalStatusUpdateView view, (string CurrentProgress, string NextSteps) texts) =>
        new(view.Summary, texts.CurrentProgress, texts.NextSteps, view.Progress, view.IsClosing, AgentLikes.From(view.Likes));
}
