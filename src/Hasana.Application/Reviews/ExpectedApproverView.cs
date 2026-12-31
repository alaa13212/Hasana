using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>Who is to approve an Expected deliverable, as its task shows them.</summary>
/// <param name="Email">The address that tells a person from another of the same name; null for a team.</param>
public sealed record ExpectedApproverView(ExpectedApprover Who, string Name, string? Email)
{
    /// <summary>The view of <paramref name="person" />.</summary>
    public static ExpectedApproverView From(PersonSummary person) => new(ExpectedApprover.Person(person.Id), person.Name, person.Email);

    /// <summary>The view of <paramref name="team" />.</summary>
    public static ExpectedApproverView From(TeamSummary team) => new(ExpectedApprover.Team(team.Id), team.Name, null);

    /// <summary>The view of who is to approve <paramref name="expected" />, whose approver is loaded; null for nobody.</summary>
    public static ExpectedApproverView? Of(ExpectedDeliverable expected) =>
        expected.Approver is { } person ? From(PersonSummary.From(person)) : expected.ApproverTeam is { } team ? From(TeamSummary.From(team)) : null;
}
