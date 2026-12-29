using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One asking of a Decision request: what was asked, of whom, and what they answered.</summary>
[Index(nameof(RequestId), nameof(Number), IsUnique = true)]
[Index(nameof(DeciderId))]
public sealed class DecisionRound : IWorkRecord, ISearchable, IReminded, IAuthorReminded, IAskedRound
{
    public const int MAX_QUESTION_LENGTH = 500;

    public const int MAX_CONTEXT_LENGTH = 5_000;

    public const int MAX_ANSWER_LENGTH = 5_000;

    /// <summary>The longest context as typed, whose mentions still hold names that are not stored.</summary>
    public const int MAX_TYPED_CONTEXT_LENGTH = MAX_CONTEXT_LENGTH * MentionLink.TYPED_LENGTH_FACTOR;

    /// <summary>The longest answer as typed, as <see cref="MAX_TYPED_CONTEXT_LENGTH" />.</summary>
    public const int MAX_TYPED_ANSWER_LENGTH = MAX_ANSWER_LENGTH * MentionLink.TYPED_LENGTH_FACTOR;

    /// <summary>The outcomes that record a decision; a round sent back records none.</summary>
    public static readonly IReadOnlyList<DecisionOutcome> DECIDING_OUTCOMES = [DecisionOutcome.OptionPicked, DecisionOutcome.Answered, DecisionOutcome.Declined];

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

    /// <summary>What the decider should know, as stored: Rich text whose mentions name their items by id; empty when not said.</summary>
    [StringLength(MAX_CONTEXT_LENGTH)] public string Context { get; set; } = string.Empty;

    /// <summary>The date a decision is wanted by.</summary>
    public DateOnly AnswerBy { get; set; }

    /// <summary>How many working days <see cref="AnswerBy" /> allows, which a later round gets again.</summary>
    public int AnswerWorkingDays { get; set; }

    /// <summary>When <see cref="AnswerBy" /> last started: on asking, or when it was started over.</summary>
    public DateTimeOffset AnswerStartedAt { get; set; }

    /// <summary>The date the decider or unrouted team was last reminded is near; null until they are.</summary>
    public DateOnly? DueSoonRemindedFor { get; set; }

    /// <summary>The date the decider or unrouted team was last told has passed; null until they are.</summary>
    public DateOnly? LateRemindedFor { get; set; }

    /// <summary>The date the Author was last told has passed; null until they are.</summary>
    public DateOnly? AuthorLateRemindedFor { get; set; }

    public DateTimeOffset AskedAt { get; set; }

    /// <summary>When the request was withdrawn during this round; null while it stands.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>The decider's answer; null while the round waits for it.</summary>
    public DecisionOutcome? Outcome { get; set; }

    /// <summary>The decider's words, stored as <see cref="Context" /> is; empty for an option picked without any.</summary>
    [StringLength(MAX_ANSWER_LENGTH)] public string Answer { get; set; } = string.Empty;

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Whether the decider's agent answered for them.</summary>
    public bool IsAnsweredByAgent { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public List<DecisionOption> Options { get; set; } = new();

    public List<Attachment> Attachments { get; set; } = new();

    /// <summary>Every ask of a decider or an unrouted team during the round.</summary>
    public List<RoundAsk> Asks { get; set; } = new();

    public DecisionRequest Request { get; set; } = null!;

    public Person Author { get; set; } = null!;

    public Person? Decider { get; set; }

    public Team? Team { get; set; }

    DateOnly IAskedRound.AnswerDate => AnswerBy;

    /// <summary><see cref="AnswerBy" /> with the working days it allows.</summary>
    public ReviewDue AnswerDue => new(AnswerBy, AnswerWorkingDays);

    /// <summary>Takes the date a decision is wanted by.</summary>
    public void SetAnswerDue(ReviewDue due)
    {
        AnswerBy = due.Date;
        AnswerWorkingDays = due.WorkingDays;
    }

    /// <summary>Forgets who was reminded of the date, for someone newly asked.</summary>
    public void ForgetReminders()
    {
        DueSoonRemindedFor = null;
        LateRemindedFor = null;
    }

    /// <summary>Folds the question, context and answer into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Question, markdown.TextOf(Context), markdown.TextOf(Answer));
}
