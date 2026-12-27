using Hasana.Application.Workload;
using Hasana.Domain.People;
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
        TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        (Team art, Team characters, Team design, Person lead, Person mona, Person sara, Person dina) = await workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            Team charactersTeam = seed.Team("Characters", artTeam);
            Team designTeam = seed.Team("Design");
            return (
                artTeam,
                charactersTeam,
                designTeam,
                seed.Person("Lina Al-Harbi", (artTeam, TeamRole.Lead)),
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Member)),
                seed.Person("Sara Al-Noor", (charactersTeam, TeamRole.Member)),
                seed.Person("Dina Al-Otaibi", (designTeam, TeamRole.Lead)));
        });
        TestWorkspace.Member leadMember = workspace.MemberFor(lead);
        long spring = await leadMember.CreateProjectAsync("Spring release", art.Id);
        DateOnly week = (await workspace.Server.Api<IWorkloadService>(leadMember.Browser).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(art.Id) }, Ct)).CurrentWeek;
        return new WorkloadCast
        {
            Workspace = workspace,
            ArtId = art.Id,
            CharactersId = characters.Id,
            DesignId = design.Id,
            Lead = leadMember,
            Mona = workspace.MemberFor(mona),
            Sara = workspace.MemberFor(sara),
            Dina = workspace.MemberFor(dina),
            SpringId = spring,
            Week = week,
        };
    }

    public ValueTask DisposeAsync() => Workspace.DisposeAsync();
}
