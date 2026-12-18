using Hasana.Domain.Comments;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>The text that stands for a Hasana <paramref name="link" /> of <paramref name="kind" />.</summary>
internal delegate string MentionText(MentionKind kind, LinkInline link);
