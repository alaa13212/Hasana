using Hasana.Domain.Drafts;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;

namespace Hasana.Application.Drafts;

/// <summary>What the draft of a Status update holds beside its current progress, with one status picked for a project or a goal, or none.</summary>
/// <param name="NextSteps">What is next, as Markdown with its mentions named for editing.</param>
public sealed record DraftUpdateView(StatusUpdateValue? Value, GoalStatus? GoalStatus, string Title, string NextSteps)
{
    /// <summary>What <paramref name="draft" /> holds of a Status update, its next steps as <paramref name="readout" /> read them; null for a draft of anything else.</summary>
    public static DraftUpdateView? From(Draft draft, DraftReadout readout) =>
        draft.Place.Kind is DraftKind.StatusUpdate or DraftKind.GoalStatusUpdate ? new DraftUpdateView(draft.Value, draft.GoalStatus, draft.Title, readout.NextSteps) : null;

    /// <summary>What <paramref name="form" /> holds.</summary>
    public static DraftUpdateView From(DraftUpdateForm form) => new(form.Value, form.GoalStatus, form.Title, form.NextSteps);

    /// <summary>This with the status picked in <paramref name="other" />, if any, in place of its own.</summary>
    public DraftUpdateView Picking(DraftUpdateView? other) => this with { Value = other?.Value ?? Value, GoalStatus = other?.GoalStatus ?? GoalStatus };

    /// <summary>This holding the next steps of <paramref name="form" />, if any, in place of its own.</summary>
    public DraftUpdateView Holding(DraftUpdateForm? form) => form is null ? this : this with { NextSteps = form.NextSteps };
}
