using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A Deliverable of the review of a task, as it shows and as it was last read, with what is kept about it and what runs as the person works on it.</summary>
public sealed record ReviewedPart(TaskDetail Detail, DeliverableView Deliverable, DeliverableView Read)
{
    public required DeliverableWork Work { get; init; }

    public required DeliverableActs Acts { get; init; }

    /// <summary>What shows the changes made here at once.</summary>
    public required ShownWithChanges<TaskDetail> Changes { get; init; }

    /// <summary>What heads it.</summary>
    public required string Title { get; init; }

    /// <summary>Whether it stands in the list of what is expected, which heads it.</summary>
    public bool IsListed { get; init; }

    /// <summary>Whether it holds its own actions, as one beside others does.</summary>
    public bool IsOneOfSeveral { get; init; }

    /// <summary>The section outlet the dialog for a link stands in; null to stand beside its button.</summary>
    public string? LinkSection { get; init; }

    /// <summary>The id of the project whose tasks come before others to mention; null for none.</summary>
    public long? ProjectId { get; init; }

    /// <summary>Whether the Approves given so far count in the next round.</summary>
    public bool ShouldCountEarlierApprovals => Detail.Review is { ShouldCountEarlierApprovals: true };

    /// <summary>Whether rejected work waits for the person to close it or rework it.</summary>
    public bool IsChoosingAfterRejection => Detail is { Status: WorkStatus.ReviewRejected, CanEdit: true };

    /// <summary>Whether the person asked to give another verdict and still may.</summary>
    public bool IsChangingVerdict => Read.CanChangeVerdict && Work.IsChangingVerdict;

    /// <summary>Whether the button of the Expected deliverable it was asked for asks about it again.</summary>
    public bool IsAskedInItem => IsListed && Detail.Expected.StandingAs(Deliverable.Id) is { } item && (item.State == ExpectedState.Missing || item.IsAskable);

    /// <summary>Whether what the person did with it shows but is not read back yet.</summary>
    public bool IsSettling => Deliverable.CanAnswer != Read.CanAnswer || Deliverable.CanChangeVerdict != Read.CanChangeVerdict || Deliverable.CanDecline != Read.CanDecline
                              || Deliverable.CanHand != Read.CanHand || Deliverable.CanRoute != Read.CanRoute || Deliverable.CanResubmit != Read.CanResubmit;
}
