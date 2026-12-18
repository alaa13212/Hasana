using Hasana.Domain.Teams;

namespace Hasana.Domain.Import;

/// <summary>Finds the Hasana team whose name best matches the name of an Asana team.</summary>
public static class TeamNameMatch
{
    private const int MIN_PARTIAL_LENGTH = 3;

    /// <summary>The team named as <paramref name="asanaName" /> ignoring case and punctuation, else the one whose name holds it or is held by it with the fewest characters apart; null when none.</summary>
    public static Team? Best(string? asanaName, IReadOnlyList<Team> teams)
    {
        string wanted = Fold(asanaName);
        if (wanted.Length == 0)
            return null;

        return teams.Where(team => Fold(team.Name) == wanted).MinBy(team => team.Id)
               ?? teams.Select(team => (Team: team, Name: Fold(team.Name)))
                   .Where(candidate => candidate.Name.Length >= MIN_PARTIAL_LENGTH && wanted.Length >= MIN_PARTIAL_LENGTH
                                       && (candidate.Name.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(candidate.Name, StringComparison.Ordinal)))
                   .OrderBy(candidate => Math.Abs(candidate.Name.Length - wanted.Length)).ThenBy(candidate => candidate.Team.Id)
                   .Select(candidate => candidate.Team).FirstOrDefault();
    }

    private static string Fold(string? name) => new(name?.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray() ?? []);
}
