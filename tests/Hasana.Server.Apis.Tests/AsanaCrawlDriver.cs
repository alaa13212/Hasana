using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Import;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the crawl of the faked Asana to its end for a workspace's tests, the clock moved while it works.</summary>
internal sealed class AsanaCrawlDriver(TestWorkspace workspace)
{
    private const int MAX_TICKS = 400;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FakeAsana Asana => workspace.Server.Asana;

    public IAsanaImportService Import => workspace.Server.Api<IAsanaImportService>(workspace.Admin.Browser);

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
        for (int attempt = 0; attempt < MAX_TICKS; attempt++)
        {
            if ((await Import.GetAsync(Ct)).Crawl.State == CrawlState.Finished)
                return;

            workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The crawl did not finish.");
    }

    /// <summary>Has Asana list exactly <paramref name="projects" />, each with the Asana team named.</summary>
    public void Offer(params (string Gid, string Name, string? Team)[] projects)
    {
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

    private static string Data(IEnumerable<JsonObject> records) => new JsonObject { ["data"] = new JsonArray(records.Cast<JsonNode>().ToArray()) }.ToJsonString();
}
