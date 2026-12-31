using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.GitHub;

/// <summary>The GitHub pull request a deliverable is, as last read.</summary>
[Index(nameof(DeliverableId), IsUnique = true)]
[Index(nameof(Owner), nameof(Repository), nameof(Number))]
public sealed class PullRequest : IWorkRecord
{
    public const int MAX_NAME_LENGTH = 100;
    public const int MAX_TITLE_LENGTH = 300;
    public const int MAX_ADDRESS_LENGTH = 500;
    public const int MAX_BRANCH_LENGTH = 255;

    /// <summary>Whether GitHub is asked about a pull request again: an open one, or, while its task is open and its current round is not over, a closed one or a merged one whose merge has not approved that round.</summary>
    public static readonly Expression<Func<PullRequest, bool>> IS_FOLLOWED = pull =>
        pull.State == PullRequestState.Open
        || (pull.Deliverable.Review.Task.ClosedAt == null
            && pull.Deliverable.Rounds.OrderByDescending(round => round.Number).Take(1).Any(round => round.IsMirrored && round.EndedAt == null
                && (pull.State == PullRequestState.Closed || round.MirroredOutcome != ReviewOutcome.Approved)));

    public long Id { get; set; }

    public long DeliverableId { get; set; }

    /// <summary>The owner of the repository, in lower case.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Owner { get; set; } = string.Empty;

    /// <summary>The name of the repository, in lower case.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Repository { get; set; } = string.Empty;

    public int Number { get; set; }

    /// <summary>The address of the pull request's page.</summary>
    [StringLength(MAX_ADDRESS_LENGTH)] public string Url { get; set; } = string.Empty;

    [StringLength(MAX_TITLE_LENGTH)] public string Title { get; set; } = string.Empty;

    public PullRequestState State { get; set; }

    public bool IsDraft { get; set; }

    /// <summary>The GitHub name of who opened it; null once their account is deleted.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string? OpenedBy { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    /// <summary>When it was merged or closed; null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>The branch it brings in.</summary>
    [StringLength(MAX_BRANCH_LENGTH)] public string SourceBranch { get; set; } = string.Empty;

    /// <summary>The branch it goes into.</summary>
    [StringLength(MAX_BRANCH_LENGTH)] public string TargetBranch { get; set; } = string.Empty;

    /// <summary>How many lines it adds.</summary>
    public int Additions { get; set; }

    /// <summary>How many lines it removes.</summary>
    public int Deletions { get; set; }

    public int ChangedFiles { get; set; }

    /// <summary>Whether GitHub could not be read the last time, leaving what is shown from before.</summary>
    public bool IsUnreadable { get; set; }

    /// <summary>Whether it is approved and waits to be merged, as its round asks.</summary>
    public bool IsAwaitingMerge { get; set; }

    /// <summary>The GitHub names of the people and teams whose review is requested.</summary>
    public List<string> RequestedNames { get; set; } = new();

    /// <summary>What GitHub decides by the rules of the branch; null where they ask for no review.</summary>
    public ReviewDecision? Decision { get; set; }

    /// <summary>The approvals and change requests that stand, one per reviewer.</summary>
    public List<StandingReview> StandingReviews { get; set; } = new();

    public DateTimeOffset ReadAt { get; set; }

    /// <summary>When the read of it last queued is due, which may be still to come; null for never.</summary>
    public DateTimeOffset? ReadRequestedAt { get; set; }

    public Deliverable Deliverable { get; set; } = null!;

    /// <summary>Where it is on its GitHub server.</summary>
    [NotMapped]
    public PullRequestAddress Address => new(Owner, Repository, Number);

    /// <summary>Its review state on GitHub: GitHub's decision or, without one, changes requested while anyone's request for them stands, else approved while an approval does.</summary>
    public ReviewDecision ReviewState =>
        Decision ?? (StandingReviews.Any(review => review.Kind == Verdict.RequestChanges) ? ReviewDecision.ChangesRequested :
            StandingReviews.Any(review => review.Kind == Verdict.Approve) ? ReviewDecision.Approved :
            ReviewDecision.ReviewRequired);

    /// <summary>Takes over what GitHub says of it; whether anything but the time of the read changed.</summary>
    public bool TakeOver(PullRequestSnapshot snapshot)
    {
        Shown before = NoteShown();
        List<StandingReview> standing = snapshot.Reviews.OrderBy(review => review.At).Select(review => new StandingReview { Login = review.Login, Kind = review.Kind, At = review.At }).ToList();
        bool hasOtherReviews = !standing.Select(Told).SequenceEqual(StandingReviews.Select(Told));

        Title = snapshot.Title.Length > MAX_TITLE_LENGTH ? snapshot.Title[..MAX_TITLE_LENGTH] : snapshot.Title;
        State = snapshot.State;
        IsDraft = snapshot.IsDraft && snapshot.State == PullRequestState.Open;
        OpenedBy = snapshot.OpenedBy;
        OpenedAt = snapshot.OpenedAt;
        ClosedAt = snapshot.ClosedAt;
        SourceBranch = snapshot.SourceBranch;
        TargetBranch = snapshot.TargetBranch;
        (Additions, Deletions, ChangedFiles) = snapshot.Size;
        IsUnreadable = false;
        ReadAt = snapshot.AskedAt;
        RequestedNames = snapshot.RequestedNames.ToList();
        Decision = snapshot.Decision;
        if (hasOtherReviews)
            StandingReviews = standing;

        return hasOtherReviews || NoteShown() != before;

        Shown NoteShown() => new(Title, State, IsDraft, IsUnreadable, Decision, string.Join('\n', RequestedNames), OpenedBy, ClosedAt, SourceBranch, TargetBranch, new PullRequestSize(Additions, Deletions, ChangedFiles));

        static (string, Verdict, DateTimeOffset) Told(StandingReview review) => (review.Login, review.Kind, review.At);
    }

    /// <summary>What a page shows of a pull request beside its reviews and the time of the read.</summary>
    // ReSharper disable NotAccessedPositionalProperty.Local -- comparing two of them reads these.
    private sealed record Shown(
        string Title,
        PullRequestState State,
        bool IsDraft,
        bool IsUnreadable,
        ReviewDecision? Decision,
        string RequestedNames,
        string? OpenedBy,
        DateTimeOffset? ClosedAt,
        string SourceBranch,
        string TargetBranch,
        PullRequestSize Size);
}
