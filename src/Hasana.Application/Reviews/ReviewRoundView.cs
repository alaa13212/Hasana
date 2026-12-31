using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A round of a deliverable with who asked for it, its verdicts, the first given first, its attachments, how often the work it asks about changed and its Review due date.</summary>
public sealed record ReviewRoundView(int Number, PersonSummary Author, DateTimeOffset SubmittedAt, IReadOnlyList<VerdictView> Verdicts, IReadOnlyList<AttachmentView>? Attachments = null, int Revision = 0, DateOnly? DueDate = null, IReadOnlyList<GitHubReviewView>? GitHubReviews = null, bool IsStartedByGitHub = false)
{
    /// <summary>Whether the Author's agent asked for them.</summary>
    public bool IsByAgent { get; init; }

    /// <summary>The Author as who asked: their agent when it did for them.</summary>
    public PersonSummary AskedBy => IsByAgent ? Author.AsAgent() : Author;

    /// <summary>The Author's words to the reviewers; empty for none.</summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>Whether GitHub decides the round, not verdicts in Hasana.</summary>
    public bool IsMirrored { get; init; }

    /// <summary>When GitHub decided it, as read; null while it waits, and for a round decided in Hasana.</summary>
    public DateTimeOffset? MirroredAt { get; init; }

    /// <summary>Whether the merge of its pull request approved it.</summary>
    public bool IsApprovedByMerge { get; init; }

    /// <summary>The verdicts that sent the work back with words, in the order given.</summary>
    public IReadOnlyList<VerdictView> Objections => Verdicts.Where(verdict => verdict is { IsObjection: true, CommentHtml.Length: > 0 }).ToList();

    /// <summary>The view of <paramref name="round" /> as <paramref name="reading" /> reads it, which needs its author, verdicts with their reviewers and attachments with whoever added them loaded.</summary>
    public static ReviewRoundView From(ReviewRound round, RoundReading reading) =>
        new(round.Number, PersonSummary.From(round.Author), round.SubmittedAt,
            round.Verdicts.Select(verdict => VerdictView.From(verdict, new VerdictReading(round, reading.Texts))).ToList(),
            AttachmentView.ListOf(round.Attachments, _ => reading.CanAttach), round.Revision, round.DueDate,
            round.GitHubReviews.OrderBy(review => review.At).Select(GitHubReviewView.From).ToList(),
            round.IsStartedByGitHub)
        {
            IsByAgent = round.IsByAgent,
            Note = round.Note,
            IsMirrored = round.IsMirrored,
            MirroredAt = round.MirroredAt,
            IsApprovedByMerge = round.IsApprovedByMerge,
        };

    /// <summary>The view of the first round as <paramref name="author" /> starts it, before anyone answered.</summary>
    public static ReviewRoundView Started(PersonSummary author, DateTimeOffset at) => new(1, author, at, []);

    /// <summary>The round after this one as <paramref name="author" /> starts it, before anyone answered.</summary>
    public ReviewRoundView Again(PersonSummary author, DateTimeOffset at) => new(Number + 1, author, at, [], DueDate: DueDate) { IsMirrored = IsMirrored };

    /// <summary>The round with <paramref name="note" /> of its Author's to the reviewers.</summary>
    public ReviewRoundView Noting(string note) => this with { Note = note };

    /// <summary>The round due on <paramref name="date" />.</summary>
    public ReviewRoundView DueOn(DateOnly? date) => this with { DueDate = date };

    /// <summary>The round with <paramref name="verdict" /> given after those it has, in place of the reviewer's last when it is a change.</summary>
    public ReviewRoundView Answered(VerdictView verdict) => this with
    {
        Verdicts = [.. Verdicts.Select(given => given.Before(verdict)), verdict],
    };
}
