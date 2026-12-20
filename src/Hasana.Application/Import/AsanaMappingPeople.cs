namespace Hasana.Application.Import;

/// <summary>What only a workspace admin sees of the mapping: the Asana teams still without a Hasana team, and the first rows of the People table, of which there are <paramref name="UserCount" />.</summary>
public readonly record struct AsanaMappingPeople(IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users, int UserCount)
{
    /// <summary>What a caller who is not a workspace admin sees: nothing.</summary>
    public static readonly AsanaMappingPeople HIDDEN = new([], [], 0);
}
