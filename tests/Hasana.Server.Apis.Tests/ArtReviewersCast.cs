using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>A workspace on its own database with Mona, Sara and Huda in an Art team that Lina leads, and Mona's Spring release project of Art.</summary>
internal sealed class ArtReviewersCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    /// <summary>Lina Haddad, the Art lead.</summary>
    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Sara { get; init; }

    public required TestWorkspace.Member Huda { get; init; }

    public required long ArtId { get; init; }

    public required long ProjectId { get; init; }

    public static async Task<ArtReviewersCast> StartAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        return new ArtReviewersCast
        {
            Workspace = workspace,
            Lina = await workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead)),
            Mona = mona,
            Sara = await workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member)),
            Huda = await workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member)),
            ArtId = art,
            ProjectId = await mona.CreateProjectAsync("Spring release", art),
        };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
