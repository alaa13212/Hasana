using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Application.People;

/// <summary>A person as a workspace admin's list of people shows them.</summary>
public sealed record ListedPerson(long Id, string Name, string Email, bool IsWorkspaceAdmin, bool IsDeactivated)
{
    /// <summary>The teams in use the person has a role in, by name.</summary>
    public IReadOnlyList<PersonTeam> Teams { get; init; } = [];

    /// <summary>Whether the person has neither a password account nor an account at the sign-in provider.</summary>
    public bool IsYetToJoin { get; init; }

    public bool HasPasswordAccount { get; init; }

    public bool HasAuthenticatorCode { get; init; }

    /// <summary>How many open tasks are assigned to the person, those the admin may not read counted.</summary>
    public int OpenTaskCount { get; init; }

    /// <summary>The people of <paramref name="people" /> in the same order, each with what <paramref name="work" /> holds of them.</summary>
    public static IReadOnlyList<ListedPerson> ListOf(IEnumerable<Person> people, ListedWork work) => people.Select(person => new ListedPerson(person.Id, person.Name, person.Email, person.IsWorkspaceAdmin, person.DeactivatedAt is not null)
    {
        Teams = work.Roles[person.Id].Select(PersonTeam.From).ToList(),
        IsYetToJoin = !person.HasJoined,
        HasPasswordAccount = person.HasPasswordAccount,
        HasAuthenticatorCode = person.HasAuthenticatorCode,
        OpenTaskCount = work.OpenTaskCounts.GetValueOrDefault(person.Id),
    }).ToList();

    /// <summary>The person once deactivated.</summary>
    public ListedPerson Deactivated() => this with { IsDeactivated = true };

    /// <summary>The person once reactivated.</summary>
    public ListedPerson Reactivated() => this with { IsDeactivated = false };

    /// <summary>The person once made a workspace admin.</summary>
    public ListedPerson MadeAdmin() => this with { IsWorkspaceAdmin = true };

    /// <summary>The person once no workspace admin.</summary>
    public ListedPerson NoLongerAdmin() => this with { IsWorkspaceAdmin = false };

    /// <summary>The person once their authenticator code is removed.</summary>
    public ListedPerson WithoutAuthenticatorCode() => this with { HasAuthenticatorCode = false };
}

/// <summary>What the people of a list have, by person: their roles, read with the team, and how many open tasks are assigned to them.</summary>
public readonly record struct ListedWork(ILookup<long, TeamMembership> Roles, IReadOnlyDictionary<long, int> OpenTaskCounts);
