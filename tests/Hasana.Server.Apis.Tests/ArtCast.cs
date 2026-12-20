using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>A workspace with Mona Al-Saud in an Art team as a member.</summary>
internal sealed class ArtCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required long ArtId { get; init; }

    /// <summary>Adds the cast to <paramref name="workspace" />, which it disposes of with itself.</summary>
    public static async Task<ArtCast> StartAsync(TestWorkspace workspace)
    {
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        return new ArtCast { Workspace = workspace, Mona = mona, ArtId = art };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
