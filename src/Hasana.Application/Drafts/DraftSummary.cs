using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the Home page lists it.</summary>
/// <param name="Excerpt">The start of the draft's text.</param>
/// <param name="AttachmentCount">How many files and links a comment draft holds.</param>
public sealed record DraftSummary(long TaskId, string TaskName, DraftKind Kind, string Excerpt, int AttachmentCount, DateTimeOffset UpdatedAt)
{
    /// <summary>The draft as listed, its whole text as the excerpt.</summary>
    public static DraftSummary From(Draft draft, TaskItem task) =>
        new(task.Id, task.Name, draft.Kind, draft.Text, draft.Attachments.Count + draft.Links.Count, draft.UpdatedAt);
}
