using Hasana.Domain.People;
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
        TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        (Team art, Person mona, Person lina, Person sara, Person huda) = await workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            return (
                artTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Lina Haddad", (artTeam, TeamRole.Lead)),
                seed.Person("Sara Nasser", (artTeam, TeamRole.Member)),
                seed.Person("Huda Karim", (artTeam, TeamRole.Member)));
        });
        TestWorkspace.Member monaMember = workspace.MemberFor(mona);
        return new ArtReviewersCast
        {
            Workspace = workspace,
            Lina = workspace.MemberFor(lina),
            Mona = monaMember,
            Sara = workspace.MemberFor(sara),
            Huda = workspace.MemberFor(huda),
            ArtId = art.Id,
            ProjectId = await monaMember.CreateProjectAsync("Spring release", art.Id),
        };
    }

    /// <summary>The cast with the id of a task, "Sketch the hero", that Lina added to the project and assigned to Mona.</summary>
    public static async Task<(ArtReviewersCast Cast, long TaskId)> StartWithTaskAsync(PostgresContainer postgres)
    {
        ArtReviewersCast cast = await StartAsync(postgres);
        long task = await cast.Lina.QuickAddAsync(cast.ProjectId, "Sketch the hero");
        await cast.Lina.AssignAsync(task, cast.Mona.Id);
        return (cast, task);
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
