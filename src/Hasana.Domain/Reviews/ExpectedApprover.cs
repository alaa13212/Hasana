namespace Hasana.Domain.Reviews;

/// <summary>Who is to approve an Expected deliverable: a person or a team.</summary>
public readonly record struct ExpectedApprover(long Id, bool IsTeam)
{
    /// <summary>The person with <paramref name="id" />.</summary>
    public static ExpectedApprover Person(long id) => new(id, IsTeam: false);

    /// <summary>The team with <paramref name="id" />.</summary>
    public static ExpectedApprover Team(long id) => new(id, IsTeam: true);
}
