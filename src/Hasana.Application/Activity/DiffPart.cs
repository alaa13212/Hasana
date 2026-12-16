using Hasana.Domain.Comments;

namespace Hasana.Application.Activity;

/// <summary>One piece of a line of a description diff: text, a private item of a kind, or the name of an item the reader may read.</summary>
/// <param name="PrivateKind">The kind of the item when the reader may not read it or it no longer exists, otherwise null.</param>
public sealed record DiffPart(DiffKind Kind, string Text, MentionKind? PrivateKind = null, bool IsName = false);
