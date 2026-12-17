using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentExtensions
{
    /// <summary>
    ///     The attachments as a screen lists them, the first added first, each removable when <paramref name="canRemove" /> says so; each
    ///     needs whoever added it loaded.
    /// </summary>
    public static IReadOnlyList<AttachmentView> ToViews(this IEnumerable<Attachment> attachments, Func<Attachment, bool> canRemove) => attachments
        .OrderBy(attachment => attachment.Id)
        .Select(attachment => new AttachmentView(attachment.Id, attachment.Name, attachment.Url, attachment.Size,
            attachment.Url is null && AttachmentMedia.Of(attachment.Name).Display == AttachmentDisplay.Image,
            PersonSummary.From(attachment.AddedBy), attachment.AddedAt, canRemove(attachment), attachment.CommentId, attachment.Scan))
        .ToList();

    /// <summary>A link attachment to the address of <paramref name="form" />, titled by its name or, when that is blank, by the address.</summary>
    public static Attachment ToLink(this NewLinkForm form)
    {
        string url = form.Url.Trim();
        string title = form.Name.Trim();
        return new Attachment { Name = title.Length > 0 ? title : url[..Math.Min(url.Length, Attachment.MAX_NAME_LENGTH)], Url = url };
    }
}
