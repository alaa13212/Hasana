using Hasana.Application.Reviews;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What runs as the person works on the review of a Deliverable.</summary>
public sealed record DeliverableActs
{
    /// <summary>Runs with whom the person routes it to.</summary>
    public required EventCallback<AskedParty> OnRoute { get; init; }

    /// <summary>Runs with whom the person passes their review on to.</summary>
    public required EventCallback<AskedParty> OnHand { get; init; }

    /// <summary>Sends that the person declines to the server, failing with the reason that is refused for.</summary>
    public required Func<DeclineReviewForm, Task> Decline { get; init; }

    /// <summary>Asks the server for the next round, failing with the reason that is refused for.</summary>
    public required Func<ResubmitForm, Task> Resubmit { get; init; }

    /// <summary>Runs once the server took that.</summary>
    public required EventCallback OnResubmitted { get; init; }

    /// <summary>Runs when the person asks for the next round as it is.</summary>
    public required EventCallback OnAskAgain { get; init; }

    /// <summary>Runs when the person asks to give another verdict.</summary>
    public required EventCallback OnChangingVerdict { get; init; }

    /// <summary>Runs once the server took a verdict.</summary>
    public required EventCallback OnAnswered { get; init; }

    /// <summary>Runs when the person leaves their verdict as it is.</summary>
    public required EventCallback OnVerdictKept { get; init; }

    /// <summary>Runs after anything else about it changed.</summary>
    public required EventCallback OnChanged { get; init; }
}
