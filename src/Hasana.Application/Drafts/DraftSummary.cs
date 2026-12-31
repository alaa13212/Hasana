using Hasana.Domain.Drafts;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the Home page lists it.</summary>
/// <param name="Excerpt">The title of a Status update, or the start of the draft's text.</param>
/// <param name="AttachmentCount">How many files and links the draft holds.</param>
public sealed record DraftSummary(DraftPlace Place, string ItemName, string Excerpt, int AttachmentCount, DateTimeOffset UpdatedAt)
{
    /// <summary>The name of the part the draft is about, as <see cref="DraftItem" /> has it.</summary>
    public string PartName { get; init; } = string.Empty;

    /// <summary>What heads the Deliverable the draft is about, as <see cref="DraftItem" /> has it.</summary>
    public DeliverableHeading? Deliverable { get; init; }

    /// <summary>The id of the task that opens to go on with the draft; null when another page does.</summary>
    public long? TaskId { get; init; }

    /// <summary>The id of the project whose page opens to go on with the draft; null when another page does.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The status picked for a project; null for none.</summary>
    public StatusUpdateValue? Value { get; init; }

    /// <summary>The status picked for a goal; null for none.</summary>
    public GoalStatus? GoalStatus { get; init; }

    /// <summary>The Form the draft answers; null for any other draft.</summary>
    public DraftedForm? Form { get; init; }

    /// <summary>The draft as listed.</summary>
    public static DraftSummary From(ListedDraft listed)
    {
        (Draft draft, DraftItem item, string excerpt, int attachmentCount) = listed;
        return new DraftSummary(draft.Place, item.Name, string.IsNullOrWhiteSpace(draft.Title) ? excerpt : draft.Title.Trim(), attachmentCount, draft.UpdatedAt)
        {
            PartName = item.PartName,
            Deliverable = item.Deliverable,
            TaskId = item.TaskId,
            ProjectId = item.ProjectId,
            Value = draft.Value,
            GoalStatus = draft.GoalStatus,
            Form = draft.Form is { } form ? DraftedForm.From(form) : null,
        };
    }
}
