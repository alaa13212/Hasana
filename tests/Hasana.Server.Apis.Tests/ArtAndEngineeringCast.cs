using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>A workspace with Mona in an Art team, an Engineering team that Lina leads, Omar, and Mona's Spring release project of Art.</summary>
internal sealed class ArtAndEngineeringCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Omar { get; init; }

    public required long ArtId { get; init; }

    public required long EngineeringId { get; init; }

    public required long ProjectId { get; init; }

    /// <summary>Adds the cast to <paramref name="workspace" />, which it disposes of with itself, with Mona and Omar in the roles <paramref name="seats" /> gives them.</summary>
    public static async Task<ArtAndEngineeringCast> StartAsync(TestWorkspace workspace, Seats? seats = null)
    {
        seats ??= new Seats();
        long art = await workspace.CreateTeamAsync("Art");
        long engineering = await workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, seats.Mona));
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        TestWorkspace.Member omar = seats.Omar is { } omarRole
            ? await workspace.AddPersonToAsync("Omar Salem", (engineering, omarRole))
            : await workspace.AddPersonAsync("Omar Salem");
        long project = await mona.CreateProjectAsync("Spring release", art);
        return new ArtAndEngineeringCast { Workspace = workspace, Mona = mona, Lina = lina, Omar = omar, ArtId = art, EngineeringId = engineering, ProjectId = project };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();

    /// <summary>Mona's role in Art, and Omar's in Engineering or null for no team.</summary>
    public sealed record Seats(TeamRole Mona = TeamRole.Member, TeamRole? Omar = TeamRole.Member);
}
