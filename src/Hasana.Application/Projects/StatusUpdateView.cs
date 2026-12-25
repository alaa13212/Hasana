using Hasana.Application.Likes;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A Status update in full; its Markdown parts are empty unless <c>CanEdit</c>, and <c>Progress</c> is null for none.</summary>
public sealed record StatusUpdateView(StatusUpdateSummary Summary, long ProjectId, bool CanEdit, string CurrentProgress, string CurrentProgressHtml, string NextSteps, string NextStepsHtml, ProgressSnapshot? Progress)
    : IStatusUpdateView<StatusUpdateValue>
{
    /// <summary>The Likes of the update.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    IStatusUpdateSummary<StatusUpdateValue> IStatusUpdateView<StatusUpdateValue>.Summary => Summary;

    /// <summary>The view of <paramref name="update" /> with what <paramref name="readout" /> read beside it.</summary>
    public static StatusUpdateView From(StatusUpdate update, StatusUpdateReadout readout) =>
        new(StatusUpdateSummary.From(update), update.ProjectId, readout.CanEdit, readout.CurrentProgress, readout.CurrentProgressHtml, readout.NextSteps, readout.NextStepsHtml,
            update.Progress)
        {
            Likes = readout.Likes,
        };
}
