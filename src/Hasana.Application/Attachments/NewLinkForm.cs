using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Attachments;

/// <summary>What attaching a link asks: where it goes, its address and the title it shows.</summary>
public sealed class NewLinkForm
{
    public AttachmentPlace Place { get; set; } = new();

    /// <summary>The address; one set without a scheme gets https://.</summary>
    [NotBlank(Refusal.MissingLink)]
    [MaxTextLength(Refusal.LinkTooLong, Attachment.MAX_URL_LENGTH)]
    [WebAddress(Refusal.InvalidLink)]
    [LeftToService(Refusal.DeliverableLinkWrongHost)]
    public string Url { get; set => field = value.AsWebAddress() ?? value; } = string.Empty;

    /// <summary>The title; empty to show the address.</summary>
    [MaxTextLength(Refusal.AttachmentNameTooLong, Attachment.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
