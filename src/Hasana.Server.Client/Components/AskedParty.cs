using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>A person, a team that picks one, or a Template role that one fills, who can be asked to approve or decide.</summary>
/// <param name="Kind">Whether it is a person, a team or a Template role.</param>
/// <param name="Detail">The words that tell a person from another of the same name; null for a team or Template role.</param>
public sealed record AskedParty(ExpectedApproverKind Kind, long Id, string Name, string? Detail)
{
    /// <summary>Whether they may not read the task until they are asked.</summary>
    public bool IsOutsider { get; init; }

    public bool IsTeam => Kind == ExpectedApproverKind.Team;

    /// <summary>The approver of an Expected deliverable that it is.</summary>
    public ExpectedApprover Approver => new(Kind, Id);

    public static AskedParty From(PersonSummary person) => new(ExpectedApproverKind.Person, person.Id, person.Name, person.Email);

    /// <summary><paramref name="people" />, those among them with <paramref name="outsiderIds" /> as people who may not read the task yet.</summary>
    public static IEnumerable<AskedParty> From(IEnumerable<PersonSummary> people, IReadOnlyList<long> outsiderIds) =>
        people.Select(person => From(person) with { IsOutsider = outsiderIds.Contains(person.Id) });

    public static AskedParty From(TeamSummary team) => new(ExpectedApproverKind.Team, team.Id, team.Name, null);

    /// <summary>The Template role <paramref name="role" />.</summary>
    public static AskedParty FromRole(INamed role) => new(ExpectedApproverKind.Role, role.Id, role.Name, null);

    /// <summary>The person, team or Template role that <paramref name="approver" /> is; null for another approver.</summary>
    public static AskedParty? From(ExpectedApproverView approver) => approver.Who.Id is { } id ? new AskedParty(approver.Who.Kind, id, approver.Name, approver.Email) : null;
}
