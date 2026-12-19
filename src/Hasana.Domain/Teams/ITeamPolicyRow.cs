namespace Hasana.Domain.Teams;

/// <summary>A named row a team's lead keeps in Team policies, which the teams below inherit.</summary>
public interface ITeamPolicyRow
{
    long Id { get; }

    long TeamId { get; }

    string Name { get; }
}
