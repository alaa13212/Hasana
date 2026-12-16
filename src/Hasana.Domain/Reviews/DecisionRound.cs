using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One asking of a Decision request: what was asked, of whom, and what they answered.</summary>
[Index(nameof(RequestId), nameof(Number), IsUnique = true)]
[Index(nameof(DeciderId))]
public sealed class DecisionRound : IWorkRecord, ISearchable
{
    /// <summary>How many working days ahead a decision is wanted by when no date is named.</summary>
    public const int DEFAULT_ANSWER_WORKING_DAYS = 2;

    public const int MAX_QUESTION_LENGTH = 500;

    public const int MAX_CONTEXT_LENGTH = 5_000;

    public const int MAX_ANSWER_LENGTH = 5_000;

    public long Id { get; set; }

    public long RequestId { get; set; }

    /// <summary>The place of the round among its request's, counting from 1.</summary>
    public int Number { get; set; }

    /// <summary>The id of the person who asked for the round.</summary>
    public long AuthorId { get; set; }

    /// <summary>The id of the person asked to decide; null while a team waits to route it.</summary>
    public long? DeciderId { get; set; }

    /// <summary>The id of the team asked to route this round to a decider; null when named directly or once routed.</summary>
    public long? TeamId { get; set; }

    [StringLength(MAX_QUESTION_LENGTH)] public string Question { get; set; } = string.Empty;

    /// <summary>What the decider should know, as plain text; empty when not said.</summary>
    [StringLength(MAX_CONTEXT_LENGTH)] public string Context { get; set; } = string.Empty;

    /// <summary>The date a decision is wanted by.</summary>
    public DateOnly AnswerBy { get; set; }

    public DateTimeOffset AskedAt { get; set; }

    /// <summary>When the request was withdrawn during this round; null while it stands.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>The decider's answer; null while the round waits for it.</summary>
    public DecisionOutcome? Outcome { get; set; }

    /// <summary>The decider's words, as plain text; empty for an option picked without any.</summary>
    [StringLength(MAX_ANSWER_LENGTH)] public string Answer { get; set; } = string.Empty;

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public List<DecisionOption> Options { get; set; } = new();

    public List<Attachment> Attachments { get; set; } = new();

    public DecisionRequest Request { get; set; } = null!;

    public Person Author { get; set; } = null!;

    public Person? Decider { get; set; }

    public Team? Team { get; set; }

    /// <summary>Folds the question, context and answer into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Question, Context, Answer);
}
