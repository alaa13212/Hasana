using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>An admin's choice of how an Asana user arrives, made while a crawl finishes.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaArrivalRaceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string USERS_SAVED = "UPDATE asana_users";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BeforeQuery _usersSaved = new(USERS_SAVED);

    private TestWorkspace _workspace = null!;

    private IAsanaMappingService Mapping => _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync() => _workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
    {
        HasanaServer.AllInOne(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_usersSaved)));
    });

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_choice_made_while_a_finishing_crawl_saves_its_users_waits_for_it_and_stays()
    {
        AsanaCrawlDriver crawl = new(_workspace);
        crawl.Offer(("1001", "Spring release", "Art"));
        crawl.Staff([("601", "Noura", "noura@alnoor.example")]);
        await crawl.CrawlAsync();
        long noura = (await UserAsync()).UserId;

        Task choosing = Task.CompletedTask;
        _usersSaved.Run(async () =>
        {
            choosing = Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = noura, Arrival = PersonArrival.AwaitsSignIn }, Ct);
            await Task.WhenAny(choosing, _workspace.WaitForBlockedAsync(1));
        });
        crawl.Staff([("601", "Noura", "noura@alnoor.example")], """{"data":[{"user":{"gid":"601"},"is_active":true,"is_guest":true}]}""");
        await crawl.CrawlAgainAsync();
        await choosing;

        AsanaUserRow chosen = await UserAsync();
        Assert.Equal((true, PersonArrival.AwaitsSignIn), (chosen.IsGuest, chosen.Arrival));
        await crawl.CrawlAgainAsync();
        Assert.Equal(PersonArrival.AwaitsSignIn, (await UserAsync()).Arrival);
    }

    private async Task<AsanaUserRow> UserAsync() => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users.Single();
}
