using Hasana.Domain.Comments;

namespace Hasana.Application.Activity;

/// <summary>One piece of a line of a description diff: text, a private item of a kind, or the name of an item the reader may read.</summary>
/// <param name="PrivateKind">The kind of the item when the reader may not read it or it no longer exists, otherwise null.</param>
public sealed record DiffPart(DiffKind Kind, string Text, MentionKind? PrivateKind = null, bool IsName = false)
{
    /// <summary>A piece of <paramref name="text" /> that is no item's name.</summary>
    public static DiffPart OfText(DiffKind kind, string text) => new(kind, text);

    /// <summary>The <paramref name="name" /> of an item the reader may read, or a piece of it.</summary>
    public static DiffPart OfName(DiffKind kind, string name) => new(kind, name, IsName: true);

    /// <summary>An item of <paramref name="itemKind" /> that the reader may not read or that no longer exists.</summary>
    public static DiffPart OfPrivate(DiffKind kind, MentionKind itemKind) => new(kind, string.Empty, itemKind);
}
