using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the crawl of the faked Asana to its end for a workspace's tests, the clock moved while it works.</summary>
internal sealed class AsanaCrawlDriver(TestWorkspace workspace)
{
    private const string PORTFOLIOS = "workspaces/100/portfolios";

    public FakeAsana Asana => workspace.Server.Asana;

    public IImportLoadService Load => workspace.Server.Api<IImportLoadService>(workspace.Admin.Browser);

    public IAsanaImportService Import => workspace.Server.Api<IAsanaImportService>(workspace.Admin.Browser);

    /// <summary>
    ///     Starts a workspace with workers and a scanner whose Art team Lina Haddad leads, and a driver for it with Asana listing the Spring release and Old site
    ///     projects of an Art team, and Lina and Nour Aziz as its people.
    /// </summary>
    public static async Task<(TestWorkspace Workspace, AsanaCrawlDriver Crawl, TestWorkspace.Member Lead)> StartWithArtTeamAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkersWithScanner);
        AsanaCrawlDriver crawl = new(workspace);
        long team = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        crawl.Staff([("600", "Lina Haddad", "lina@example.com"), ("601", "Nour Aziz", "nour@example.com")]);
        return (workspace, crawl, lead);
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

    /// <summary>Has Asana list exactly <paramref name="projects" />, open to its whole workspace and with the Asana team named, and no portfolio.</summary>
    public void Offer(params (string Gid, string Name, string? Team)[] projects)
    {
        OfferPortfolios();
        Asana.Changed["workspaces/100/projects"] = Data(projects.Select(project => new JsonObject { ["gid"] = project.Gid, ["name"] = project.Name, ["archived"] = false }));
        foreach ((string gid, string name, string? team) in projects)
        {
            JsonObject record = new() { ["gid"] = gid, ["name"] = name, ["archived"] = false, ["privacy_setting"] = "public_to_workspace" };
            if (team is not null)
                record["team"] = new JsonObject { ["gid"] = $"5{gid}", ["name"] = team };

            Asana.Changed[$"projects/{gid}"] = new JsonObject { ["data"] = record }.ToJsonString();
        }
    }

    /// <summary>Has Asana list exactly <paramref name="users" />, and <paramref name="memberships" /> as its reply on their memberships, or each as an active member when that is null.</summary>
    public void Staff((string Gid, string Name, string? Email)[] users, string? memberships = null)
    {
        Asana.Changed["workspaces/100/users"] = Data(users.Select(user => new JsonObject { ["gid"] = user.Gid, ["name"] = user.Name, ["email"] = user.Email }));
        Asana.Changed["workspaces/100/workspace_memberships"] = memberships
            ?? Data(users.Select(user => new JsonObject { ["user"] = new JsonObject { ["gid"] = user.Gid }, ["is_active"] = true, ["is_guest"] = false }));
    }

    private static string Data(IEnumerable<JsonObject> records) => new JsonObject { ["data"] = new JsonArray(records.Cast<JsonNode>().ToArray()) }.ToJsonString();
}
