using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;

namespace Hasana.Domain.Drafts;

/// <summary>A link on a comment draft, which becomes an attachment once the comment is posted.</summary>
public sealed class DraftLink
{
    [StringLength(Attachment.MAX_URL_LENGTH)] public string Url { get; set; } = string.Empty;

    /// <summary>The title; empty to show the address.</summary>
    [StringLength(Attachment.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;
}
