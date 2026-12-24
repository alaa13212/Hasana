using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>The <see cref="ArtReviewersCast" /> beside an Engineering team that Omar leads.</summary>
internal sealed record EngineeringCast(ArtReviewersCast Art, TestWorkspace.Member Omar, long TeamId)
{
    public static async Task<EngineeringCast> StartAsync(PostgresContainer postgres)
    {
        ArtReviewersCast art = await ArtReviewersCast.StartAsync(postgres);
        long team = await art.Workspace.CreateTeamAsync("Engineering");
        return new EngineeringCast(art, await art.Workspace.AddPersonToAsync("Omar Salem", (team, TeamRole.Lead)), team);
    }
}
