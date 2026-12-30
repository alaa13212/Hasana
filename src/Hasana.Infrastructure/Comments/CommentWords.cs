using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Comments;

/// <summary>The words of a comment as they are stored and what those mention.</summary>
internal sealed record CommentWords(StoredText Body, IReadOnlyList<MentionLink> Mentions)
{
    /// <summary>Whether a reader sees anything of them: a character, a Mention or a picture.</summary>
    public required bool IsSeen { get; init; }

    /// <summary>The words <paramref name="typed" /> gives a comment; refuses with <see cref="Refusal.CommentTooLong" />.</summary>
    public static CommentWords Read(string typed, IMarkdownText markdown, CancellationToken cancellationToken)
    {
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(typed, markdown, cancellationToken);
        MarkdownDocument document = body.Value.ParseMarkdown(cancellationToken);
        return new CommentWords(body, document.Mentions()) { IsSeen = document.HasWordsBesides([]) };
    }

    /// <summary>Refuses with <see cref="Refusal.MissingComment" /> when a comment with these words, and with files or links when <paramref name="hasAttachments" />, shows nothing.</summary>
    public void RequireSeen(bool hasAttachments = false)
    {
        if (!IsSeen && !hasAttachments)
            throw new RefusedException(Refusal.MissingComment);
    }
}
