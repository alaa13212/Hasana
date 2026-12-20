using Hasana.Application.Workload;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A workspace on its own database where Lina leads Art and owns its Spring release project, Mona works in Art, Sara works in Characters below Art, and Dina leads Design.
/// </summary>
internal sealed class WorkloadCast : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public required TestWorkspace Workspace { get; init; }

    public required long ArtId { get; init; }

    public required long CharactersId { get; init; }

    public required long DesignId { get; init; }

    /// <summary>Lina Al-Harbi, the Art lead.</summary>
    public required TestWorkspace.Member Lead { get; init; }

    public required TestWorkspace.Member Mona { get; init; }

    public required TestWorkspace.Member Sara { get; init; }

    public required TestWorkspace.Member Dina { get; init; }

    public required long SpringId { get; init; }

    /// <summary>The first day of the week the Workload shows as the current one.</summary>
    public required DateOnly Week { get; init; }

    public static async Task<WorkloadCast> StartAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        long characters = await workspace.CreateTeamAsync("Characters", art);
        long design = await workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Al-Harbi", (art, TeamRole.Lead));
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member sara = await workspace.AddPersonToAsync("Sara Al-Noor", (characters, TeamRole.Member));
        TestWorkspace.Member dina = await workspace.AddPersonToAsync("Dina Al-Otaibi", (design, TeamRole.Lead));
        long spring = await lead.CreateProjectAsync("Spring release", art);
        DateOnly week = (await workspace.Server.Api<IWorkloadService>(lead.Browser).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(art) }, Ct)).CurrentWeek;
        return new WorkloadCast
        {
            Workspace = workspace,
            ArtId = art,
            CharactersId = characters,
            DesignId = design,
            Lead = lead,
            Mona = mona,
            Sara = sara,
            Dina = dina,
            SpringId = spring,
            Week = week,
        };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
