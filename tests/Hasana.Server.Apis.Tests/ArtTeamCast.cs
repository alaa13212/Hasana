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
        long studio = await workspace.CreateTeamAsync("Studio");
        long art = await workspace.CreateTeamAsync("Art", studio);
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Farouk", (studio, TeamRole.Lead));
        TestWorkspace.Member sami = await workspace.AddPersonToAsync("Sami Nasser", (art, TeamRole.Lead));
        TestWorkspace.Member dina = await workspace.AddPersonToAsync("Dina Saleh", (art, TeamRole.Dispatcher));
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member omar = await workspace.AddPersonAsync("Omar Haddad");
        long project = await mona.CreateProjectAsync("Spring release", art);
        return new ArtTeamCast
        {
            Workspace = workspace,
            Lina = lina,
            Sami = sami,
            Dina = dina,
            Mona = mona,
            Omar = omar,
            StudioId = studio,
            ArtId = art,
            ProjectId = project,
        };
    }
}
