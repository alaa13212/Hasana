using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A workspace with an Art team under Studio that Lina leads, with Mona and Huda in it, an Engineering team that Rami leads, with Omar in it, and Mona's Spring release
///     project of Art with one task.
/// </summary>
internal sealed class StudioCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Huda { get; init; }

    public required TestWorkspace.Member Rami { get; init; }

    public required TestWorkspace.Member Omar { get; init; }

    public required long StudioId { get; init; }

    public required long ArtId { get; init; }

    public required long EngineeringId { get; init; }

    public required long ProjectId { get; init; }

    public required long TaskId { get; init; }

    public static async Task<StudioCast> StartAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await workspace.CreateTeamAsync("Studio");
        long art = await workspace.CreateTeamAsync("Art", studio);
        long engineering = await workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member huda = await workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member));
        TestWorkspace.Member rami = await workspace.AddPersonToAsync("Rami Aziz", (engineering, TeamRole.Lead));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Sketch the hero");
        return new StudioCast
        {
            Workspace = workspace,
            Lina = lina,
            Mona = mona,
            Huda = huda,
            Rami = rami,
            Omar = omar,
            StudioId = studio,
            ArtId = art,
            EngineeringId = engineering,
            ProjectId = project,
            TaskId = task,
        };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
