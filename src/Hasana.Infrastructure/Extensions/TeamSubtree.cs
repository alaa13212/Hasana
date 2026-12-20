using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Extensions;

/// <summary>A team with the teams below it, in tree order, the team itself first, and the whole tree they sit in.</summary>
internal sealed record TeamSubtree(TeamTree Tree, IReadOnlyList<Team> Teams)
{
    public Team Top => Teams[0];

    public long[] Ids => Teams.Select(team => team.Id).ToArray();
}
