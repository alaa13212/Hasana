using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The Text pictures of goals, Forms, projects and templates. Its callers hold the owner of the text and save the change.</summary>
internal interface ITextPictures
{
    /// <summary>Refuses unless the caller may change the text that <paramref name="place" /> adds a picture to, with the reason the text itself is refused for, and with <see cref="Refusal.UnknownAttachment" /> for a place that names anything else too.</summary>
    Task RequirePlaceAsync(AttachmentPlace place, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="texts" />, about to be written for <paramref name="owner" />, showing in place of each picture of anything else the copy that the owner has of it, which it is given when the
    ///     caller may read the picture. Any other picture stays as it is. Each Text picture a copy stands in for is recorded as shown. It comes before the change of the texts, which <see cref="FollowAsync" /> comes after.
    /// </summary>
    Task<IReadOnlyList<StoredText>> OwnAsync(TextOwner owner, IReadOnlyList<StoredText> texts, CancellationToken cancellationToken);

    /// <summary>Saves what the open change has made so far, and records which pictures of <paramref name="owner" /> its texts show now and which they show no more.</summary>
    Task FollowAsync(TextOwner owner, CancellationToken cancellationToken);

    /// <summary>Gives the new owner of each of <paramref name="copies" />, which is saved, its own copies of the ready pictures the text shows, and answers the texts with them in place and without any other attachment.</summary>
    Task<IReadOnlyList<string>> CopyAsync(IReadOnlyList<TextCopy> copies, CancellationToken cancellationToken);

    /// <summary>Holds the pictures with <paramref name="pictureIds" /> until the open change ends, and answers which of them are still shown.</summary>
    Task<ShownPictures> HoldAndFindShownAsync(long[] pictureIds, CancellationToken cancellationToken);
}
