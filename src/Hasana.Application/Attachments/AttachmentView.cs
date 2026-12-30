using Hasana.Application.People;
using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>An attachment as a screen lists it; <c>Url</c> is null for a file, <c>CommentId</c> for one that is on no comment and <c>AddedBy</c> for one from outside.</summary>
/// <param name="HasSmallCopy">Whether <see cref="SmallCopyAddress" /> gives a small copy of the picture.</param>
/// <param name="CanRemove">Whether the caller may take it off.</param>
public sealed record AttachmentView(
    long Id,
    string Name,
    string? Url,
    long Size,
    bool HasSmallCopy,
    PersonSummary? AddedBy,
    DateTimeOffset AddedAt,
    bool CanRemove = false,
    long? CommentId = null,
    ScanState Scan = ScanState.Ready)
{
    /// <summary>Where the file is read from, or where the link leads.</summary>
    public string Address => Url ?? AttachmentRoutes.ContentPathOf(Id);

    /// <summary>Where the small copy of the picture is read from, when there is one.</summary>
    public string SmallCopyAddress => AttachmentRoutes.SmallCopyPathOf(Id);

    /// <summary>Whether a click on it opens the Attachment viewer: a ready file of a kind the viewer shows.</summary>
    public bool IsViewable => Scan == ScanState.Ready && AttachmentMedia.IsViewable(Name, Url);

    /// <summary>Whether it may be a Wizard round: a ready JSON file on the task itself.</summary>
    public bool CanBeWizardRound => Scan == ScanState.Ready && CommentId is null && Url is null && AttachmentMedia.IsJson(Name);

    /// <summary>
    ///     The attachments as a screen lists them, the first added first, each removable when <paramref name="canRemove" /> says so; each
    ///     needs whoever added it loaded.
    /// </summary>
    public static IReadOnlyList<AttachmentView> ListOf(IEnumerable<Attachment> attachments, Func<Attachment, bool> canRemove) => attachments
        .OrderBy(attachment => attachment.Id)
        .Select(attachment => From(attachment, canRemove(attachment)))
        .ToList();

    /// <summary>The file <paramref name="uploaded" /> on a comment that is being sent, before Hasana has read it with the others.</summary>
    public static AttachmentView BeingAdded(UploadedFile uploaded, DateTimeOffset now) => new(uploaded.Id, uploaded.Name, Url: null, uploaded.Size, HasSmallCopy: false, AddedBy: null, now);

    /// <summary>The <paramref name="links" /> of a comment that is being sent, with ids below zero until Hasana gives them theirs.</summary>
    public static IEnumerable<AttachmentView> BeingAdded(IEnumerable<NewLinkForm> links, DateTimeOffset now) =>
        links.Select((link, index) => new AttachmentView(-1 - index, link.Name.Length > 0 ? link.Name : link.Url, link.Url, Size: 0, HasSmallCopy: false, AddedBy: null, now));

    /// <summary>The attachment told from others by <paramref name="id" /> and added by <paramref name="adder" />.</summary>
    public AttachmentView Told(long id, PersonSummary? adder) => this with { Id = id, AddedBy = adder };

    /// <summary>The view of <paramref name="attachment" />, which needs whoever added it loaded.</summary>
    public static AttachmentView From(Attachment attachment, bool canRemove) =>
        new(attachment.Id, attachment.Name, attachment.Url, attachment.Size,
            attachment.HasSmallCopy,
            attachment.AddedById is null ? null : PersonSummary.From(attachment.AddedBy!), attachment.AddedAt, canRemove, attachment.CommentId, attachment.Scan);
}
