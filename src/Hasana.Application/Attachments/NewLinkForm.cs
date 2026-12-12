using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>What attaching a link asks: where it goes, its address and the title it shows.</summary>
public sealed class NewLinkForm
{
    public AttachmentPlace Place { get; set; } = new();

    [NotBlank(Refusal.MissingLink)]
    [MaxTextLength(Refusal.LinkTooLong, Attachment.MAX_URL_LENGTH)]
    [WebAddress(Refusal.InvalidLink)]
    public string Url { get; set; } = string.Empty;

    /// <summary>The title; empty to show the address.</summary>
    [MaxTextLength(Refusal.AttachmentNameTooLong, Attachment.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
