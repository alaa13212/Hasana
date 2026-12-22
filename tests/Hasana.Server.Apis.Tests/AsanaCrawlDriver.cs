using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the crawl of the faked Asana to its end for a workspace's tests, the clock moved while it works.</summary>
internal sealed class AsanaCrawlDriver(TestWorkspace workspace)
{
    private const int MAX_TICKS = 400;

    private const string PORTFOLIOS = "workspaces/100/portfolios";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FakeAsana Asana => workspace.Server.Asana;

    public IImportLoadService Load => workspace.Server.Api<IImportLoadService>(workspace.Admin.Browser);

    public IAsanaImportService Import => workspace.Server.Api<IAsanaImportService>(workspace.Admin.Browser);

    /// <summary>
    ///     Starts an isolated workspace with workers and a scanner whose Art team Lina Haddad leads, and a driver for it with Asana listing the Spring release and Old site
    ///     projects of an Art team, and Lina and Nour Aziz as its people.
    /// </summary>
    public static async Task<(TestWorkspace Workspace, AsanaCrawlDriver Crawl, TestWorkspace.Member Lead)> StartWithArtTeamAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkersWithScanner);
        AsanaCrawlDriver crawl = new(workspace);
        long team = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        crawl.Staff([("600", "Lina Haddad", "lina@example.com"), ("601", "Nour Aziz", "nour@example.com")]);
        return (workspace, crawl, lead);
    }

    /// <summary>Saves the token, picks the workspace of the recordings, crawls it and waits for the crawl to finish.</summary>
    public async Task CrawlAsync()
    {
        await Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await CrawlAgainAsync();
    }

    /// <summary>Starts a crawl and waits for it to finish.</summary>
    public async Task CrawlAgainAsync()
    {
        await Import.StartCrawlAsync(Ct);
        await UntilAsync(view => view.Crawl.State == CrawlState.Finished, "The crawl did not finish.");
    }

    /// <summary>Waits for the load that runs to end and returns the view it ends with.</summary>
    public Task<AsanaImportView> UntilLoadedAsync() => UntilAsync(view => view.Load is { State: not ImportLoadState.Running }, "The load did not end.");

    /// <summary>Runs the bulk import to its end and returns the view it ends with.</summary>
    public async Task<AsanaImportView> LoadEverythingAsync()
    {
        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        AsanaImportView view = await UntilLoadedAsync();
        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        return view;
    }

    /// <summary>Adds the members of the JSON object <paramref name="facts" /> to Asana's record of an offered project.</summary>
    public void Describe(string gid, string facts)
    {
        JsonObject reply = JsonNode.Parse(Asana.Changed[$"projects/{gid}"])!.AsObject();
        JsonObject record = reply["data"]!.AsObject();
        foreach ((string name, JsonNode? value) in JsonNode.Parse(facts)!.AsObject())
            record[name] = value?.DeepClone();

        Asana.Changed[$"projects/{gid}"] = reply.ToJsonString();
    }

    /// <summary>Has Asana list exactly <paramref name="portfolios" />, open to its whole workspace, each listing the projects and portfolios with the Asana ids given.</summary>
    public void OfferPortfolios(params (string Gid, string Name, string[] Items)[] portfolios)
    {
        Asana.Changed[PORTFOLIOS] = Data(portfolios.Select(portfolio => new JsonObject { ["gid"] = portfolio.Gid, ["name"] = portfolio.Name, ["privacy_setting"] = "public_to_domain" }));
        foreach ((string gid, string _, string[] items) in portfolios)
        {
            DescribePortfolio(gid, "{}");
            Asana.Changed[$"portfolios/{gid}/items"] = Data(items.Select(item => new JsonObject
            {
                ["gid"] = item,
                ["resource_type"] = item.StartsWith('4') ? "portfolio" : "project",
                ["name"] = $"Item {item}",
            }));
            Asana.Changed[$"memberships/{gid}"] = Data([]);
        }
    }

    /// <summary>Adds the members of the JSON object <paramref name="facts" /> to Asana's record of an offered portfolio.</summary>
    public void DescribePortfolio(string gid, string facts)
    {
        JsonObject reply = JsonNode.Parse(Asana.Changed[PORTFOLIOS])!.AsObject();
        JsonNode record = reply["data"]!.AsArray().Single(portfolio => portfolio!["gid"]!.GetValue<string>() == gid)!;
        foreach ((string name, JsonNode? value) in JsonNode.Parse(facts)!.AsObject())
            record[name] = value?.DeepClone();

        Asana.Changed[PORTFOLIOS] = reply.ToJsonString();
        Asana.Changed[$"portfolios/{gid}"] = new JsonObject { ["data"] = record.DeepClone() }.ToJsonString();
    }

    /// <summary>Has Asana list exactly <paramref name="projects" />, each with the Asana team named, and no portfolio.</summary>
    public void Offer(params (string Gid, string Name, string? Team)[] projects)
    {
        OfferPortfolios();
        Asana.Changed["workspaces/100/projects"] = Data(projects.Select(project => new JsonObject { ["gid"] = project.Gid, ["name"] = project.Name, ["archived"] = false }));
        foreach ((string gid, string name, string? team) in projects)
        {
            JsonObject record = new() { ["gid"] = gid, ["name"] = name, ["archived"] = false };
            if (team is not null)
                record["team"] = new JsonObject { ["gid"] = $"5{gid}", ["name"] = team };

            Asana.Changed[$"projects/{gid}"] = new JsonObject { ["data"] = record }.ToJsonString();
        }
    }

    /// <summary>Has Asana list exactly <paramref name="users" />, each a member unless <paramref name="memberships" /> says otherwise.</summary>
    public void Staff((string Gid, string Name, string? Email)[] users, string memberships = """{"data":[]}""")
    {
        Asana.Changed["workspaces/100/users"] = Data(users.Select(user => new JsonObject { ["gid"] = user.Gid, ["name"] = user.Name, ["email"] = user.Email }));
        Asana.Changed["workspaces/100/workspace_memberships"] = memberships;
    }

    /// <summary>Moves the clock on until the import's view shows <paramref name="isDone" />, and returns that view.</summary>
    private async Task<AsanaImportView> UntilAsync(Func<AsanaImportView, bool> isDone, string failure)
    {
        for (int attempt = 0; attempt < MAX_TICKS; attempt++)
        {
            AsanaImportView view = await Import.GetAsync(Ct);
            if (isDone(view))
                return view;

            workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail(failure);
        return null!;
    }

    private static string Data(IEnumerable<JsonObject> records) => new JsonObject { ["data"] = new JsonArray(records.Cast<JsonNode>().ToArray()) }.ToJsonString();
}
