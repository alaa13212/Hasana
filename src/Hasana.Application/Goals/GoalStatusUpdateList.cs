namespace Hasana.Application.Goals;

/// <summary>A goal's Status updates, <c>Latest</c> in full and those <c>Earlier</c> newest first.</summary>
/// <param name="CanPost">Whether the reader may post one now, which nobody may for a closed goal.</param>
public sealed record GoalStatusUpdateList(bool CanPost, GoalStatusUpdateView? Latest, IReadOnlyList<GoalStatusUpdateSummary> Earlier);
