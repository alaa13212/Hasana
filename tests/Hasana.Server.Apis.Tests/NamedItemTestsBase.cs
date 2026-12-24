using Hasana.Application.Portfolios;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A workspace for finding items by name: Mona leads Art, which has a public and a private project, and Omar is in Engineering.</summary>
public abstract class NamedItemTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected QueryCount Queries { get; } = new();

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected TestWorkspace.Member Mona { get; private set; } = null!;

    private protected TestWorkspace.Member Omar { get; private set; } = null!;

    private protected long Art { get; private set; }

    private protected long Engineering { get; private set; }

    private protected long Public { get; private set; }

    private protected long Private { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(Queries)));
        });
        Engineering = await Workspace.CreateTeamAsync("Engineering");
        Omar = await Workspace.AddPersonToAsync("Omar Haddad", (Engineering, TeamRole.Member));
        Art = await Workspace.CreateTeamAsync("Art");
        Mona = await Workspace.AddPersonToAsync("Mona Saud", (Art, TeamRole.Lead));
        Public = await Mona.CreateProjectAsync("Spring release", Art);
        Private = await Mona.CreateProjectAsync("Secret plans", (Art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await Workspace.DisposeAsync();

    private protected IPortfolioService PortfoliosOf(TestWorkspace.Member member) => Workspace.Server.Api<IPortfolioService>(member.Browser);

    /// <summary>Creates an item of every kind named after Orion, with a task, a project and a portfolio that only Art may read.</summary>
    private protected async Task<OrionItems> CreateOrionAsync()
    {
        TestWorkspace.Member person = await Workspace.AddPersonToAsync("Orion Nasser", (Art, TeamRole.Member));
        long team = await Workspace.CreateTeamAsync("Orion crew");
        long project = await Mona.CreateProjectAsync("Orion film", Art);
        long portfolio = await PortfoliosOf(Mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Orion launches", TeamId = Art }, Ct);
        long task = await Mona.QuickAddAsync(Public, "Orion poster");
        long secret = await Mona.QuickAddAsync(Private, "Orion secret");
        await Mona.CreateProjectAsync("Orion hidden", (Art, ItemVisibility.Private));
        await PortfoliosOf(Mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Orion private", TeamId = Art, Visibility = ItemVisibility.Private }, Ct);
        return new OrionItems(person, team, project, portfolio, task, secret);
    }

    /// <summary>The ids of what <see cref="CreateOrionAsync" /> made, <c>Secret</c> being the task only Art may read.</summary>
    private protected sealed record OrionItems(TestWorkspace.Member Person, long Team, long Project, long Portfolio, long Task, long Secret);
}
