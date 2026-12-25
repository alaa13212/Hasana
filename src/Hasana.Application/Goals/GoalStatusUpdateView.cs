using Hasana.Application.Likes;
using Hasana.Application.Projects;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal's Status update in full; its Markdown parts are empty unless <c>CanEdit</c>, and <c>Progress</c> is null for a goal that had no measure and for an imported update that did not close it.</summary>
public sealed record GoalStatusUpdateView(GoalStatusUpdateSummary Summary, long GoalId, bool CanEdit, string CurrentProgress, string CurrentProgressHtml, string NextSteps, string NextStepsHtml, GoalStanding? Progress)
    : IStatusUpdateView<GoalStatus>
{
    /// <summary>The Likes of the update.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>Whether it is the update that closed the goal, which is still closed.</summary>
    public bool IsClosing { get; init; }

    IStatusUpdateSummary<GoalStatus> IStatusUpdateView<GoalStatus>.Summary => Summary;

    /// <summary>The view of <paramref name="update" />, whose goal and author, when it has one, are loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static GoalStatusUpdateView From(GoalStatusUpdate update, StatusUpdateReadout readout) =>
        new(GoalStatusUpdateSummary.SUMMARY_OF(update), update.GoalId, readout.CanEdit, readout.CurrentProgress, readout.CurrentProgressHtml, readout.NextSteps, readout.NextStepsHtml, update.Progress)
        {
            Likes = readout.Likes,
            IsClosing = update.Goal.ClosingUpdateId == update.Id,
        };
}
