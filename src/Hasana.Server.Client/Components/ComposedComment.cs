using Hasana.Application.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Components;

/// <summary>What a comment box holds: the words as Markdown, the files that arrived for it and its links.</summary>
public sealed record ComposedComment(string Text, IReadOnlyList<SentFile> Files, IReadOnlyList<NewLinkForm> Links)
{
    /// <summary>An empty box.</summary>
    public static readonly ComposedComment NOTHING = new(string.Empty, [], []);

    /// <summary>This with what <paramref name="later" /> holds after it.</summary>
    public ComposedComment FollowedBy(ComposedComment later) => new(Text.FollowedBy(later.Text), [.. Files, .. later.Files], [.. Links, .. later.Links]);

    /// <summary>The files and links as a page lists them from <paramref name="now" /> on, before the server has them; a link has an id below zero.</summary>
    public IReadOnlyList<AttachmentView> ListedAt(DateTimeOffset now) =>
    [
        .. Files.Select(file => AttachmentView.BeingAdded(new UploadedFile(file.Id!.Value, file.Name, file.Size), now)),
        .. AttachmentView.BeingAdded(Links, now),
    ];
}
