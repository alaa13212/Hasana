using Hasana.Application.Import;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Changes of the import from Asana whose admin, Noor, is deactivated while they wait for another change of it.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaLostRightsTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The advisory lock a change of the import holds.</summary>
    private const long IMPORT_LOCK_KEY = 0x48_41_53_41_4E_49;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _noor = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _noor = await _workspace.AddAdminAsync("Noor Al-Saud");
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Lobby", "Lobby crew"));
        _crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await _crawl.CrawlAsync();
        await _workspace.Server.StopWorkersAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_admin_deactivated_while_their_change_of_the_import_waits_changes_nothing()
    {
        long games = await _workspace.CreateTeamAsync("Games");
        IAsanaImportService import = _workspace.Server.Api<IAsanaImportService>(_noor.Browser);
        IAsanaMappingService mapping = _workspace.Server.Api<IAsanaMappingService>(_noor.Browser);
        IImportLoadService load = _workspace.Server.Api<IImportLoadService>(_noor.Browser);
        long project = await _crawl.ProjectIdAsync("Spring release");
        long portfolio;
        long user;
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            portfolio = await db.AsanaPortfolios.Select(row => row.Id).SingleAsync(Ct);
            user = await db.AsanaUsers.Where(row => row.Name == "Nour Aziz").Select(row => row.Id).SingleAsync(Ct);
        }

        Func<Task>[] changes =
        [
            () => import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct),
            () => import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct),
            () => import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = project, IsIncluded = false }, Ct),
            () => mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = portfolio, TeamId = games }, Ct),
            () => mapping.CreateTeamAsync(new NewMappedTeamForm { AsanaTeamName = "Lobby crew" }, Ct),
            () => mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = user, Arrival = PersonArrival.AwaitsSignIn }, Ct),
            () => load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [project] }, Ct),
            () => import.CloseImportAsync(Ct),
        ];

        List<Refusal?> outcomes = new();
        foreach (Func<Task> change in changes)
        {
            await new RivalChange($"SELECT pg_advisory_xact_lock({IMPORT_LOCK_KEY})", db => SetDeactivatedAsync(db, HasanaServer.START))
                .GoFirstAsync(_workspace.Server, async () => outcomes.Add(await TestWorkspace.OutcomeAsync(change)));
            await using HasanaDbContext db = _workspace.OpenDatabase();
            await SetDeactivatedAsync(db, null);
        }

        Assert.Equal(Enumerable.Repeat<Refusal?>(Refusal.NotWorkspaceAdmin, changes.Length), outcomes);
        await using HasanaDbContext after = _workspace.OpenDatabase();
        Assert.Equal(_workspace.Admin.Id, (await after.AsanaImports.SingleAsync(Ct)).TokenSavedById);
        Assert.False(await after.Teams.AnyAsync(team => team.Name == "Lobby crew", Ct));
        Assert.False(await after.ImportLoads.AnyAsync(Ct));
        Assert.False((await _crawl.Import.GetAsync(Ct)).IsClosed);
    }

    private Task SetDeactivatedAsync(HasanaDbContext db, DateTimeOffset? at) =>
        db.People.Where(person => person.Id == _noor.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, at), Ct);
}
