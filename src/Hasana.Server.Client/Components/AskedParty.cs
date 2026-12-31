using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>A person, a team that picks one, or a Template role that one fills, who can be asked to approve or decide.</summary>
/// <param name="Detail">The words that tell a person from another of the same name; null for a team or Template role.</param>
public sealed record AskedParty(long Id, string Name, string? Detail, bool IsTeam)
{
    /// <summary>Whether they may not read the task until they are asked.</summary>
    public bool IsOutsider { get; init; }

    /// <summary>Whether it is a Template role.</summary>
    public bool IsRole { get; init; }

    /// <summary>The approver of an Expected deliverable that it is.</summary>
    public ExpectedApprover Approver => IsRole ? ExpectedApprover.Role(Id) : IsTeam ? ExpectedApprover.Team(Id) : ExpectedApprover.Person(Id);

    public static AskedParty From(PersonSummary person) => new(person.Id, person.Name, person.Email, IsTeam: false);

    /// <summary><paramref name="people" />, those among them with <paramref name="outsiderIds" /> as people who may not read the task yet.</summary>
    public static IEnumerable<AskedParty> From(IEnumerable<PersonSummary> people, IReadOnlyList<long> outsiderIds) =>
        people.Select(person => From(person) with { IsOutsider = outsiderIds.Contains(person.Id) });

    public static AskedParty From(TeamSummary team) => new(team.Id, team.Name, null, IsTeam: true);

    /// <summary>The Template role <paramref name="role" />.</summary>
    public static AskedParty FromRole(INamed role) => new(role.Id, role.Name, null, IsTeam: false) { IsRole = true };

    /// <summary>The person, team or Template role that <paramref name="approver" /> is; null for another approver.</summary>
    public static AskedParty? From(ExpectedApproverView approver) => approver.Who.Id is { } id
        ? new AskedParty(id, approver.Name, approver.Email, approver.Who.Kind == ExpectedApproverKind.Team) { IsRole = approver.Who.Kind == ExpectedApproverKind.Role }
        : null;
}
