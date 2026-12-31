using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What is asked of one deliverable: its name, whether it is optional, its kind and link, its reviewers and its approval rule.</summary>
public sealed class DeliverableForm : DueFormBase
{
    /// <summary>What was asked in Hasana when a pull request was picked last; null before one is.</summary>
    private AskedInHasana? _beforePullRequest;

    /// <summary>The id of the deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>The Expected deliverable a new round is asked for, whose name and kind it takes; null for none.</summary>
    public long? ExpectedId { get; set; }

    /// <summary>The Review type the request is asked with; null for none.</summary>
    public long? TypeId { get; set; }

    /// <summary>Needed only when the review has several deliverables asked without a Review type; a typed one takes its type's name.</summary>
    [MaxTextLength(Refusal.DeliverableNameTooLong, Deliverable.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    public bool IsOptional { get; set; }

    /// <summary>The kind a new deliverable is asked as, among those the task offers; null for a plain deliverable. A deliverable that exists keeps its kind.</summary>
    public long? KindId { get; set; }

    /// <summary>The link a deliverable of a kind that carries one has.</summary>
    [MaxTextLength(Refusal.InvalidDeliverableLink, DeliverableLink.MAX_LENGTH)]
    public string Link { get; set; } = string.Empty;

    /// <summary>The files the caller uploaded for the round this asks for; not read for a deliverable that is changed.</summary>
    [LeftOut(Refusal.FilesStillUploading, When = nameof(IsUploading))]
    public IReadOnlyList<DeliverableFile> Files { get; set; } = [];

    /// <summary>Whether files for the deliverable are on their way.</summary>
    [JsonIgnore]
    public bool IsUploading => Uploads.IsAny;

    /// <summary>The uploads for the kind the deliverable has now.</summary>
    [JsonIgnore]
    public DeliverableUploads Uploads { get; set; } = new();

    /// <summary>
    ///     The address of the GitHub pull request the deliverable is, which GitHub then decides; empty for any other work.
    /// </summary>
    [NotBlank(Refusal.InvalidPullRequestAddress, When = nameof(IsPullRequest))]
    [MaxTextLength(Refusal.InvalidPullRequestAddress, PullRequest.MAX_ADDRESS_LENGTH)]
    public string PullRequestUrl { get; set; } = string.Empty;

    /// <summary>Whether the kind picked for the deliverable carries a pull request, whose address may still be missing.</summary>
    [JsonIgnore]
    public bool IsPullRequestKind { get; set; }

    /// <summary>The people named; those a project rule requires are added to them unless the deliverable is optional.</summary>
    [NotEmpty(Refusal.MissingReviewer, When = nameof(IsAskedOfReviewers))]
    public IReadOnlyList<long> ReviewerIds { get; set; } = [];

    /// <summary>The team asked to route this deliverable to a teammate; null when naming people directly.</summary>
    public long? TeamId { get; set; }

    [DefinedValue(Refusal.UnknownApprovalRule)]
    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves needed under <see cref="ApprovalRule.AtLeast" />; ignored under the other rules.</summary>
    [Chosen(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    [PositiveNumber(Refusal.InvalidApprovalCount, When = nameof(IsCounted))]
    public int? ApprovalsAsked { get; set; }

    /// <summary>The Review due date; null keeps the one it has, or gives a new deliverable the default.</summary>
    [LeftOut(Refusal.AnswerDueInPast, When = nameof(IsDueInPast))]
    public DateOnly? DueDate { get; set; }

    /// <summary>Whether the rule takes a number of Approves.</summary>
    public bool IsCounted => Rule == ApprovalRule.AtLeast;

    /// <summary>Whether no team is named to route the deliverable.</summary>
    public bool HasNoTeam => TeamId is null;

    /// <summary>Whether the deliverable is a pull request.</summary>
    public bool IsPullRequest => IsPullRequestKind || !string.IsNullOrWhiteSpace(PullRequestUrl);

    /// <summary>Whether people are to be named to review it.</summary>
    public bool IsAskedOfReviewers => HasNoTeam && !IsPullRequest;

    protected override DateOnly? AskedDue => DueDate;

    /// <summary>
    ///     Makes the new deliverable one of <paramref name="kind" />, null for a plain one, without the link, files, files on their way or pull request address of the
    ///     kind before. A pull request asks <paramref name="gitHubApprovals" /> and nobody in Hasana; any other kind picked after it asks what stood before it.
    /// </summary>
    public void Become(DeliverableKindView? kind, int? gitHubApprovals)
    {
        KindId = kind?.Id;
        Link = string.Empty;
        Files = [];
        Uploads = new DeliverableUploads();
        PullRequestUrl = string.Empty;
        bool isPullRequest = kind is { IsMirrored: true };
        if (isPullRequest == IsPullRequestKind)
            return;

        IsPullRequestKind = isPullRequest;
        if (isPullRequest)
        {
            _beforePullRequest = new AskedInHasana(ReviewerIds, TeamId, Rule, ApprovalsAsked);
            (ReviewerIds, TeamId, Rule, ApprovalsAsked) = ([], null, default, gitHubApprovals);
        }
        else if (_beforePullRequest is { } before)
            (ReviewerIds, TeamId, Rule, ApprovalsAsked) = before;
    }

    /// <summary>What is asked about <paramref name="item" />, whose reviewers are still to be named, with the link it had when its review in <paramref name="review" />, null for none, was cancelled or sent it back.</summary>
    public static DeliverableForm For(ExpectedDeliverableView item, WorkReviewView? review)
    {
        DeliverableView? before = review?.Deliverables.FirstOrDefault(deliverable => deliverable.Id == item.DeliverableId && deliverable is { IsOver: true, Outcome: ReviewOutcome.Pending } or { Outcome: ReviewOutcome.ChangesRequested });
        return new DeliverableForm
        {
            ExpectedId = item.Id,
            KindId = item.Kind?.Id,
            Name = item.GoesBy.Name ?? string.Empty,
            IsPullRequestKind = item.Kind is { Carries: DeliverableCarries.PullRequest },
            Link = before?.Link ?? string.Empty,
            PullRequestUrl = before?.PullRequest?.Url ?? string.Empty,
        };
    }

    /// <summary>Whom a deliverable asks in Hasana, and how many of them must approve.</summary>
    private sealed record AskedInHasana(IReadOnlyList<long> ReviewerIds, long? TeamId, ApprovalRule Rule, int? ApprovalsAsked);
}
