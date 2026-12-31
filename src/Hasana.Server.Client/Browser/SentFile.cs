using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Browser;

/// <summary>
///     A file the browser was asked to send: the id of the attachment it became, or what it was refused for; neither when it could not
///     be sent at all, or when someone without an account sent it, who gets a <see cref="Seal" />.
/// </summary>
public sealed record SentFile(string Name, long Size, long? Id = null, Refusal? Refusal = null)
{
    /// <summary>What stands for picked files that were not sent and whose names could not be read.</summary>
    public static SentFile UNNAMED { get; } = new(string.Empty, 0);

    /// <summary>Whether it stands for picked files whose names could not be read.</summary>
    public bool IsUnnamed => Name.Length == 0;

    /// <summary>What someone without an account names the file by as they send their Form; null for the file of anyone else.</summary>
    public string? Seal { get; init; }

    /// <summary>Whether the server took it.</summary>
    public bool IsTaken => Id is not null || Seal is not null;

    /// <summary>What stands for it in a text, as Markdown; null for one that is no attachment, or no picture or audio.</summary>
    public string? Markdown => Id is { } id && AttachmentMedia.Of(Name).IsShownInText
        ? $"![{string.Concat(Name.Where(letter => letter is not ('[' or ']' or '\\')))}]({new MentionLink(MentionKind.Attachment, id).ToAddress()})"
        : null;
}
