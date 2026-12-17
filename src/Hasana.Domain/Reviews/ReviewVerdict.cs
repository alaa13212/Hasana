using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A verdict one reviewer gave on one round.</summary>
[Index(nameof(RoundId))]
public sealed class ReviewVerdict : IWorkRecord, ISearchable
{
    public const int MAX_COMMENT_LENGTH = 5_000;

    public long Id { get; set; }

    public long RoundId { get; set; }

    public long ReviewerId { get; set; }

    public Verdict Kind { get; set; }

    /// <summary>The reviewer's words, as plain text; empty for an Approve given without any.</summary>
    [StringLength(MAX_COMMENT_LENGTH)] public string Comment { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>The revision of the round when the verdict was given.</summary>
    public int Revision { get; set; }

    /// <summary>Whether it is an Approve the task had already returned on, which no other round counts.</summary>
    public bool IsBeforeReturn { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public ReviewRound Round { get; set; } = null!;

    public Person Reviewer { get; set; } = null!;

    /// <summary>Folds the comment into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Comment);
}
