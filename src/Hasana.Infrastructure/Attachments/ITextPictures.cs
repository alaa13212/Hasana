using Hasana.Application.Attachments;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The Text pictures of goals, Forms, projects and templates. Its callers hold the owner of the text and save the change.</summary>
internal interface ITextPictures
{
    /// <summary>Refuses unless the caller may change the text that <paramref name="place" /> adds a picture to, with the reason the text itself is refused for, and with <see cref="Refusal.UnknownAttachment" /> for a place that names anything else too.</summary>
    Task RequirePlaceAsync(AttachmentPlace place, CancellationToken cancellationToken);

    /// <summary>Saves what the open change has made so far, and records which pictures of <paramref name="owner" /> its texts show now and which they show no more.</summary>
    Task FollowAsync(TextOwner owner, CancellationToken cancellationToken);

    /// <summary>Gives the new owner of <paramref name="copy" />, which is saved, its own copies of the ready pictures the text shows, and answers the text with them in place and without any other attachment.</summary>
    Task<string> CopyAsync(TextCopy copy, CancellationToken cancellationToken);
}
