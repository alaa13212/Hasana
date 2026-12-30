using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>What is asked of one deliverable: its name, whether it is optional, its kind and link, its reviewers and its approval rule.</summary>
public sealed class DeliverableForm
{
    /// <summary>The id of the deliverable changed; null for a new one.</summary>
    public long? Id { get; set; }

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
    [MaxTextLength(Refusal.InvalidPullRequestAddress, PullRequest.MAX_ADDRESS_LENGTH)]
    public string PullRequestUrl { get; set; } = string.Empty;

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

    /// <summary>The first day that can be picked, as known where the date is picked; null where it is not known.</summary>
    [JsonIgnore]
    public EarliestDue? EarliestDue { get; set; }

    /// <summary>Whether the date picked is before the first day that can be.</summary>
    [JsonIgnore]
    public bool IsDueInPast => EarliestDue?.IsBrokenBy(DueDate) == true;

    /// <summary>Whether the rule takes a number of Approves.</summary>
    public bool IsCounted => Rule == ApprovalRule.AtLeast;

    /// <summary>Whether no team is named to route the deliverable.</summary>
    public bool HasNoTeam => TeamId is null;

    /// <summary>Whether the deliverable is a pull request.</summary>
    public bool IsPullRequest => TypeId is null && !string.IsNullOrWhiteSpace(PullRequestUrl);

    /// <summary>Whether people are to be named to review it.</summary>
    public bool IsAskedOfReviewers => HasNoTeam && !IsPullRequest;
}
