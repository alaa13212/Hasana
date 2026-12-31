using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;

namespace Hasana.Server.Client.Components;

/// <summary>A person, or a team that picks one, who can be asked to approve or decide.</summary>
/// <param name="Detail">The words that tell a person from another of the same name; null for a team.</param>
public sealed record AskedParty(long Id, string Name, string? Detail, bool IsTeam)
{
    /// <summary>Whether they may not read the task until they are asked.</summary>
    public bool IsOutsider { get; init; }

    public static AskedParty From(PersonSummary person) => new(person.Id, person.Name, person.Email, IsTeam: false);

    /// <summary><paramref name="people" />, those among them with <paramref name="outsiderIds" /> as people who may not read the task yet.</summary>
    public static IEnumerable<AskedParty> From(IEnumerable<PersonSummary> people, IReadOnlyList<long> outsiderIds) =>
        people.Select(person => From(person) with { IsOutsider = outsiderIds.Contains(person.Id) });

    public static AskedParty From(TeamSummary team) => new(team.Id, team.Name, null, IsTeam: true);

    public static AskedParty From(ExpectedApproverView approver) => new(approver.Who.Id, approver.Name, approver.Email, approver.Who.IsTeam);
}
