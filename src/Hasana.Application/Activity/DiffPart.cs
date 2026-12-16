using Hasana.Domain.Comments;

namespace Hasana.Application.Activity;

/// <summary>One piece of a line of a description diff.</summary>
/// <param name="Text">The text as written, with a Mention or inline attachment shown as its current name; empty for a private item.</param>
/// <param name="PrivateKind">The kind of the item when the reader may not read it or it no longer exists, otherwise null.</param>
public sealed record DiffPart(DiffKind Kind, string Text, MentionKind? PrivateKind = null);
