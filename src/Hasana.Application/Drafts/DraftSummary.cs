namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the Home page lists it.</summary>
/// <param name="TaskId">The id of the task it comments on; null, as its name is, for the answers to a Form.</param>
/// <param name="AttachmentCount">How many files and links the draft holds.</param>
public sealed record DraftSummary(long? TaskId, string? TaskName, string Excerpt, int AttachmentCount, DateTimeOffset UpdatedAt)
{
    /// <summary>The Form it answers; null for a comment.</summary>
    public DraftedForm? Form { get; init; }

    /// <summary>The draft as listed.</summary>
    public static DraftSummary From(ListedDraft listed) => new(listed.Task?.Id, listed.Task?.Name, listed.Excerpt, listed.AttachmentCount, listed.Draft.UpdatedAt)
    {
        Form = listed.Draft.Form is { } form ? DraftedForm.From(form) : null,
    };
}
