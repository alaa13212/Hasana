using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.AspNetCore.Hosting;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A workspace on its own database where Lina leads Studio, above Art; Sami leads Art, Dina dispatches it, Mona works in it and owns its Spring release project; Omar is in
///     no team.
/// </summary>
internal sealed class ArtTeamCast : IAsyncDisposable
{
    public required TestWorkspace Workspace { get; init; }

    public required TestWorkspace.Member Lina { get; init; }

    public required TestWorkspace.Member Sami { get; init; }

    public required TestWorkspace.Member Dina { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Omar { get; init; }

    public required long StudioId { get; init; }

    public required long ArtId { get; init; }

    public required long ProjectId { get; init; }

    /// <summary>Starts the cast, on the morning of <paramref name="startOn" /> when it is given.</summary>
    public static async Task<ArtTeamCast> StartAsync(PostgresContainer postgres, DateOnly? startOn = null)
    {
        TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        if (startOn is { } day)
            MoveTo(workspace, day);

        return await FillAsync(workspace);
    }

    /// <summary>Starts the cast on an install with an https address.</summary>
    public static async Task<ArtTeamCast> StartOnHttpsAsync(PostgresContainer postgres) => await FillAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps));

    /// <summary>Starts the cast on a server that runs every background worker.</summary>
    public static async Task<ArtTeamCast> StartWithWorkersAsync(PostgresContainer postgres) => await FillAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));

    /// <summary>Starts the cast on a server that also scans files for malware.</summary>
    public static async Task<ArtTeamCast> StartWithScannerAsync(PostgresContainer postgres) => await FillAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkersWithScanner));

    /// <summary>Starts the cast on a server of its own built with <paramref name="configure" />.</summary>
    public static async Task<ArtTeamCast> StartAsync(PostgresContainer postgres, Action<IWebHostBuilder> configure) => await FillAsync(await TestWorkspace.StartAloneAsync(postgres, configure));

    /// <summary>Moves the clock to 06:00 UTC on <paramref name="day" />.</summary>
    public void MoveTo(DateOnly day) => MoveTo(Workspace, day);

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();

    private static void MoveTo(TestWorkspace workspace, DateOnly day) => workspace.Server.Clock.SetUtcNow(new DateTimeOffset(day.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero));

    private static async Task<ArtTeamCast> FillAsync(TestWorkspace workspace)
    {
        (Team studio, Team art, Person lina, Person sami, Person dina, Person mona, Person omar) = await workspace.SeedAsync(seed =>
        {
            Team studioTeam = seed.Team("Studio");
            Team artTeam = seed.Team("Art", studioTeam);
            return (
                studioTeam,
                artTeam,
                seed.Person("Lina Farouk", (studioTeam, TeamRole.Lead)),
                seed.Person("Sami Nasser", (artTeam, TeamRole.Lead)),
                seed.Person("Dina Saleh", (artTeam, TeamRole.Dispatcher)),
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Omar Haddad"));
        });
        TestWorkspace.Member monaMember = workspace.MemberFor(mona);
        long project = await monaMember.CreateProjectAsync("Spring release", art.Id);
        return new ArtTeamCast
        {
            Workspace = workspace,
            Lina = workspace.MemberFor(lina),
            Sami = workspace.MemberFor(sami),
            Dina = workspace.MemberFor(dina),
            Mona = monaMember,
            Omar = workspace.MemberFor(omar),
            StudioId = studio.Id,
            ArtId = art.Id,
            ProjectId = project,
        };
    }
}
