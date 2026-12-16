using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the Home page lists it.</summary>
/// <param name="Excerpt">The start of the draft's text.</param>
/// <param name="AttachmentCount">How many files and links a comment draft holds.</param>
public sealed record DraftSummary(long TaskId, string TaskName, DraftKind Kind, string Excerpt, int AttachmentCount, DateTimeOffset UpdatedAt)
{
    /// <summary>The draft as listed.</summary>
    public static DraftSummary From(ListedDraft listed) => new(
        listed.Task.Id, listed.Task.Name, listed.Draft.Kind, listed.Excerpt, listed.Draft.Attachments.Count + listed.Draft.Links.Count, listed.Draft.UpdatedAt);
}
