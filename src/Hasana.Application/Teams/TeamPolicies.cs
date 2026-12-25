namespace Hasana.Application.Teams;

/// <summary>A team's current policies and its policy change list, newest first, and the Review types and deliverable kinds it offers, its own and those inherited.</summary>
public sealed record TeamPolicies(
    long TeamId,
    bool IsLeadOnly,
    bool IsClaimingAllowed,
    int TriageTargetWorkingDays,
    IReadOnlyList<TeamMember> Dispatchers,
    IReadOnlyList<PolicyChange> Changes,
    IReadOnlyList<ReviewTypeView> ReviewTypes,
    IReadOnlyList<DeliverableKindView> DeliverableKinds)
{
    /// <summary>Whether outsiders and Agents assign the team a task only through one of its Offered forms.</summary>
    public bool IsFormRequired { get; init; }

    /// <summary>Whether the team has an Offered form that takes answers, without which requiring one has no effect.</summary>
    public bool HasOpenForm { get; init; }

    /// <summary>A form prefilled with the team's current policies.</summary>
    public TeamPoliciesForm ToForm() => new()
    {
        TeamId = TeamId,
        IsLeadOnly = IsLeadOnly,
        IsClaimingAllowed = IsClaimingAllowed,
        IsFormRequired = IsFormRequired,
        TriageTargetWorkingDays = TriageTargetWorkingDays,
        DispatcherIds = Dispatchers.Select(dispatcher => dispatcher.PersonId).ToList(),
    };
}
