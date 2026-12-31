using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Reviews;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.Reviews;

/// <summary>Who is to approve an Expected deliverable, as its task or template shows them.</summary>
/// <param name="Name">The name of the person, team or Template role; empty for the other kinds.</param>
/// <param name="Email">The address that tells a person from another of the same name; null for the other kinds.</param>
public sealed record ExpectedApproverView(ExpectedApprover Who, string Name, string? Email)
{
    /// <summary>The view of whoever asks for the work.</summary>
    public static ExpectedApproverView ASKER { get; } = new(ExpectedApprover.ASKER, string.Empty, null);

    /// <summary>Whether it is a person who is deactivated or a team that is retired.</summary>
    public bool IsGone { get; init; }

    /// <summary>The view of <paramref name="person" />.</summary>
    public static ExpectedApproverView From(PersonSummary person) => new(ExpectedApprover.Person(person.Id), person.Name, person.Email);

    /// <summary>The view of <paramref name="team" />.</summary>
    public static ExpectedApproverView From(TeamSummary team) => new(ExpectedApprover.Team(team.Id), team.Name, null);

    /// <summary>The view of whoever fills the Template role <paramref name="role" />.</summary>
    public static ExpectedApproverView FromRole(INamed role) => new(ExpectedApprover.Role(role.Id), role.Name, null);

    /// <summary>The view of who is to approve <paramref name="expected" />, whose approver is loaded; null for nobody.</summary>
    public static ExpectedApproverView? Of(ExpectedDeliverableBase expected) => expected switch
    {
        { Approver: { } person } => From(PersonSummary.From(person)) with { IsGone = person.IsDeactivated },
        { ApproverTeam: { } team } => From(TeamSummary.From(team)) with { IsGone = team.IsRetired },
        TemplateExpectedDeliverable { ApproverRole: { } role } => FromRole(role),
        { NamedApprover: { } approver } => new ExpectedApproverView(approver, string.Empty, null),
        _ => null,
    };
}
