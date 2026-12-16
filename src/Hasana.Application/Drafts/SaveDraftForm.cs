using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>What saving a draft asks: which draft, its text, the version the screen last saw, and for a comment the files uploaded for it and its links.</summary>
public sealed class SaveDraftForm : ICompositeForm
{
    public long TaskId { get; set; }

    [DefinedValue(Refusal.UnknownDraftKind)]
    public DraftKind Kind { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>The version of the draft the screen last saw; 0 when it saw none. A screen that saw a draft is refused once it is discarded or posted.</summary>
    public long BaseVersion { get; set; }

    /// <summary>The ids of the files the caller uploaded for the comment; none for a description.</summary>
    public List<long> AttachmentIds { get; set; } = new();

    /// <summary>The links of the comment; none for a description.</summary>
    public List<NewLinkForm> Links { get; set; } = new();

    [JsonIgnore]
    public IEnumerable<object> Parts => Links;
}
