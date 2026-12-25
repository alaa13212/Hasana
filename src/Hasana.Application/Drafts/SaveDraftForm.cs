using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Validation;
using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>What saving a draft asks: where it is written, the text, the version the screen last saw, the files uploaded for it and its links.</summary>
public sealed class SaveDraftForm : ICompositeForm
{
    public DraftPlace Place { get; set; }

    /// <summary>The text as Markdown; the current progress of a Status update.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>What a Status update holds beside its text; null for a draft of anything else.</summary>
    public DraftUpdateForm? Update { get; set; }

    /// <summary>The version of the draft the screen last saw; 0 when it saw none. A screen that saw a draft is refused once it is discarded or posted.</summary>
    public long BaseVersion { get; set; }

    /// <summary>The ids of the files the caller uploaded for the comment; none for a draft of anything else than a comment on a task.</summary>
    public List<long> AttachmentIds { get; set; } = new();

    /// <summary>The links of the comment, as <see cref="AttachmentIds" />.</summary>
    public List<NewLinkForm> Links { get; set; } = new();

    [JsonIgnore]
    public IEnumerable<object> Parts => Update is null ? Links : [.. Links, Update];
}
