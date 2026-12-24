using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Browser;

/// <summary>
///     A file the browser was asked to send: the id of the attachment it became, or what it was refused for; neither when it could not
///     be sent at all.
/// </summary>
public sealed record SentFile(string Name, long Size, long? Id = null, Refusal? Refusal = null)
{
    /// <summary>What stands for it in a text, as Markdown; null for one that is no attachment, or no picture or audio.</summary>
    public string? Markdown => Id is { } id && AttachmentMedia.Of(Name).IsShownInText
        ? $"![{string.Concat(Name.Where(letter => letter is not ('[' or ']' or '\\')))}]({new MentionLink(MentionKind.Attachment, id).ToAddress()})"
        : null;
}
