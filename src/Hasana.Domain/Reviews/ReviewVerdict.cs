using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A verdict one reviewer gave on one round.</summary>
[Index(nameof(RoundId))]
public sealed class ReviewVerdict : IWorkRecord, ISearchable
{
    public const int MAX_COMMENT_LENGTH = 5_000;

    /// <summary>The longest comment as typed, whose mentions still hold names that are not stored.</summary>
    public const int MAX_TYPED_COMMENT_LENGTH = MAX_COMMENT_LENGTH * MentionLink.TYPED_LENGTH_FACTOR;

    public long Id { get; set; }

    public long RoundId { get; set; }

    public long ReviewerId { get; set; }

    /// <summary>Whether the reviewer's agent gave it for them.</summary>
    public bool IsByAgent { get; set; }

    public Verdict Kind { get; set; }

    /// <summary>The reviewer's words, as stored: Rich text whose mentions name their items by id; empty for an Approve given without any.</summary>
    [StringLength(MAX_COMMENT_LENGTH)] public string Comment { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>The last revision of the round the verdict stands for: the one it was given on, or a later one that only <see cref="ReviewRound.Revise" /> made.</summary>
    public int Revision { get; set; }

    /// <summary>Whether it is an Approve the task had already returned on, which no other round counts.</summary>
    public bool IsBeforeReturn { get; set; }

    /// <summary>Whether its reviewer gave another in its place.</summary>
    public bool IsReplaced { get; set; }

    /// <summary>Whether it took the place of one its reviewer gave before on the same round.</summary>
    public bool IsChange { get; set; }

    /// <summary>What was done about it, while it stood on the current round, that leaves it final; null for nothing.</summary>
    public VerdictFinality? Finality { get; set; }

    /// <summary>Whether it is an Approve or objection that was not replaced.</summary>
    public bool IsAnswer => !IsReplaced && Kind != Verdict.Comment;

    /// <summary>Whether it asks for changes or rejects and was not replaced.</summary>
    public bool IsObjection => !IsReplaced && Kind is (Verdict.RequestChanges or Verdict.Reject);

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public ReviewRound Round { get; set; } = null!;

    public Person Reviewer { get; set; } = null!;

    /// <summary>Folds the comment into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(markdown.TextOf(Comment));
}
