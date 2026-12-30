using Hasana.Domain.Teams;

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

    /// <summary>Whether another team stands above the team.</summary>
    public bool HasTeamAbove { get; init; }

    /// <summary>The policies of <paramref name="team" /> with what <paramref name="readout" /> holds.</summary>
    public static TeamPolicies From(Team team, TeamPoliciesReadout readout) => new(
        team.Id,
        team.IsLeadOnly,
        team.IsClaimingAllowed,
        team.TriageTargetWorkingDays,
        readout.Dispatchers.OrderBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(member => member.PersonId).ToList(),
        readout.Changes.Select(PolicyChange.FromEntity).ToList(),
        readout.ReviewTypes,
        readout.DeliverableKinds)
    {
        IsFormRequired = team.IsFormRequired,
        HasOpenForm = readout.HasOpenForm,
        HasTeamAbove = team.ParentId is not null,
    };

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

    /// <summary>The policies with <paramref name="type" /> in place of the Review type with its id, or after the others when none has it.</summary>
    public TeamPolicies With(ReviewTypeView type) => this with { ReviewTypes = ReviewTypes.Any(own => own.Id == type.Id) ? ReviewTypes.Select(own => own.Id == type.Id ? type : own).ToList() : [.. ReviewTypes, type] };

    /// <summary>The policies with <paramref name="kind" /> in place of the deliverable kind with its id, or the inherited one it replaces, or after the others when none has it.</summary>
    public TeamPolicies With(DeliverableKindView kind) => this with { DeliverableKinds = DeliverableKinds.Any(own => own.IsChangedAs(kind.Id)) ? DeliverableKinds.Select(own => own.IsChangedAs(kind.Id) ? kind : own).ToList() : [.. DeliverableKinds, kind] };

    /// <summary>The policies without <paramref name="type" />.</summary>
    public TeamPolicies Without(ReviewTypeView type) => this with { ReviewTypes = ReviewTypes.Where(own => own.Id != type.Id).ToList() };
}

/// <summary>What is read beside a team for its policies: its Dispatchers, its policy changes, newest first, the Review types and deliverable kinds it offers, and whether it has an Offered form that takes answers.</summary>
public readonly record struct TeamPoliciesReadout(
    IReadOnlyList<TeamMember> Dispatchers,
    IReadOnlyList<TeamPolicyChange> Changes,
    IReadOnlyList<ReviewTypeView> ReviewTypes,
    IReadOnlyList<DeliverableKindView> DeliverableKinds,
    bool HasOpenForm);
