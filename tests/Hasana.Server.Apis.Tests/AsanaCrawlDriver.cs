using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the crawl of the faked Asana to its end for a workspace's tests, the clock moved while it works.</summary>
internal sealed class AsanaCrawlDriver(TestWorkspace workspace)
{
    private const int MAX_TICKS = 400;

    private const string PORTFOLIOS = "workspaces/100/portfolios";

    private const string SHARED_PORTFOLIOS = "workspaces/100/portfolio_memberships";

    private const string STARRED_PORTFOLIOS = "workspaces/100/favorites";

    private const string GOALS = "workspaces/100/goals";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
        await DrainJobsAsync();
        await UntilAsync(view => view.Crawl.State == CrawlState.Finished, "The crawl did not finish.");
    }

    /// <summary>Waits for the load that runs to end and returns the view it ends with.</summary>
    public async Task<AsanaImportView> UntilLoadedAsync()
    {
        await DrainJobsAsync();
        return await UntilAsync(view => view.Load is { State: not ImportLoadState.Running }, "The load did not end.");
    }

    /// <summary>Runs the bulk import to its end and returns the view it ends with.</summary>
    public async Task<AsanaImportView> LoadEverythingAsync()
    {
        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        AsanaImportView view = await UntilLoadedAsync();
        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        return view;
    }

    /// <summary>
    ///     Crawls, then starts a load of <paramref name="kind" />, a trial taking Spring release, and brings its projects in with the workers stopped, leaving the step after them, which
    ///     joins them, for the test to run; the load's id.
    /// </summary>
    public async Task<long> LoadProjectsAsync(ImportLoadKind kind = ImportLoadKind.Bulk)
    {
        await CrawlAsync();
        return await LoadCrawledProjectsAsync(kind);
    }

    /// <summary>As <see cref="LoadProjectsAsync" />, of what is crawled already.</summary>
    public async Task<long> LoadCrawledProjectsAsync(ImportLoadKind kind = ImportLoadKind.Bulk)
    {
        await workspace.Server.StopWorkersAsync();
        await StartAsync(kind, kind == ImportLoadKind.Trial ? ["Spring release"] : []);
        long load;
        await using (HasanaDbContext db = workspace.Server.OpenDatabase())
            load = await db.ImportLoads.Select(row => row.Id).SingleAsync(Ct);

        while (await HasProjectLeftAsync(load))
            await RunSliceAsync(load);

        return load;
    }

    /// <summary>As <see cref="LoadProjectsAsync" />, leaving only the link step for the test to run.</summary>
    public async Task<long> LoadUntilLinkingAsync(ImportLoadKind kind = ImportLoadKind.Bulk)
    {
        long load = await LoadProjectsAsync(kind);
        await RunSliceAsync(load);
        while (await HasPortfolioLeftAsync(load))
            await RunSliceAsync(load);

        return load;
    }

    /// <summary>Runs the slice the load is at, as its queued job would, until <paramref name="kill" /> breaks it off.</summary>
    public async Task RunSliceAsync(long load, CancellationToken? kill = null)
    {
        int slice;
        await using (HasanaDbContext db = workspace.Server.OpenDatabase())
            slice = await db.ImportLoads.Where(row => row.Id == load).Select(row => row.Slice).SingleAsync(Ct);

        await RunAsync(new ImportSlice(load, slice), kill);
    }

    /// <summary>Runs <paramref name="slice" />, as its queued job would, until <paramref name="kill" /> breaks it off.</summary>
    public async Task RunAsync(ImportSlice slice, CancellationToken? kill = null)
    {
        await using AsyncServiceScope scope = workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJobHandler<ImportSlice>>().HandleAsync(slice, kill ?? Ct);
    }

    /// <summary>Starts a load of <paramref name="kind" /> with the crawled projects <paramref name="names" />.</summary>
    public async Task StartAsync(ImportLoadKind kind, params string[] names)
    {
        List<long> picked = new();
        foreach (string name in names)
            picked.Add(await ProjectIdAsync(name));

        await Load.StartAsync(new ImportLoadForm { Kind = kind, ProjectIds = picked }, Ct);
    }

    /// <summary>The id of the Asana project <paramref name="name" />.</summary>
    public async Task<long> ProjectIdAsync(string name) => (await Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;

    /// <summary>Has the crawled project <paramref name="name" /> arrive as <paramref name="kind" />.</summary>
    public async Task ChooseKindAsync(string name, ProjectKind kind) => await workspace.Server.Api<IAsanaMappingService>(workspace.Admin.Browser)
        .ChangeKindAsync(new ProjectKindChoice { ProjectId = await ProjectIdAsync(name), Kind = kind }, Ct);

    /// <summary>The report of the latest load.</summary>
    public Task<ImportReportView> ReportAsync() => Load.GetReportAsync(new ImportReportQuery(), Ct);

    /// <summary>What the report of the latest load lists, but for the entry on forms and rules that every report holds.</summary>
    public async Task<IReadOnlyList<ImportReportRow>> LossesAsync() => (await ReportAsync()).Entries.Where(entry => entry.Kind != ImportReportKind.FormsAndRulesLeftOut).ToList();

    /// <summary>Has Asana list <paramref name="tasks" />, a JSON array, as the tasks of the project <paramref name="gid" />.</summary>
    public void Fill(string gid, string tasks) => Asana.Changed[$"projects/{gid}/tasks"] = $$"""{"data":{{tasks}}}""";

    /// <summary>Has Asana list exactly <paramref name="templates" /> as the task templates of the project <paramref name="gid" />, each making the task the JSON object given describes.</summary>
    public void OfferTaskTemplates(string gid, params (string Gid, string Name, string Task)[] templates)
    {
        Asana.Changed[$"task_templates/of/{gid}"] = Data(templates.Select(template => new JsonObject { ["gid"] = template.Gid, ["name"] = template.Name }));
        foreach ((string template, string name, string task) in templates)
            Asana.Changed[$"task_templates/{template}"] = new JsonObject { ["data"] = new JsonObject { ["gid"] = template, ["name"] = name, ["template"] = JsonNode.Parse(task) } }.ToJsonString();
    }

    /// <summary>Has Asana list exactly <paramref name="teams" /> as its teams, each with the project templates the JSON array given describes.</summary>
    public void OfferProjectTemplates(params (string Gid, string Name, string Templates)[] teams)
    {
        Asana.Changed["workspaces/100/teams"] = Data(teams.Select(team => new JsonObject { ["gid"] = team.Gid, ["name"] = team.Name }));
        foreach ((string gid, string _, string templates) in teams)
            Asana.Changed[$"project_templates/of/{gid}"] = $$"""{"data":{{templates}}}""";
    }

    /// <summary>Has the Asana task <paramref name="task" /> hold only <paramref name="files" />, kept by Asana.</summary>
    public void Attach(string task, params (string Gid, string Name)[] files)
    {
        Asana.Changed[$"attachments/{task}"] = $$"""{"data":[{{string.Join(',', files.Select(file => $$"""{"gid":"{{file.Gid}}","name":"{{file.Name}}","host":"asana"}"""))}}]}""";
        foreach ((string gid, string name) in files)
        {
            Asana.Files[gid] = "content";
            Asana.Changed[$"attachments/{gid}"] = $$"""{"data":{"gid":"{{gid}}","name":"{{name}}","host":"asana","download_url":"https://asanausercontent.example/files/{{gid}}"} }""";
        }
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

    /// <summary>Has Asana name the offered portfolios on the lists of those the token's owner owns, is a member of and starred only as <paramref name="lists" /> say, by Asana id.</summary>
    public void ListPortfolios((string[] Owned, string[] Shared, string[] Starred) lists)
    {
        JsonArray offered = JsonNode.Parse(Asana.Changed[PORTFOLIOS])!["data"]!.AsArray();
        Asana.Changed[PORTFOLIOS] = Data(offered.Where(portfolio => lists.Owned.Contains(portfolio!["gid"]!.GetValue<string>())).Select(portfolio => portfolio!.DeepClone().AsObject()));
        Asana.Changed[SHARED_PORTFOLIOS] = Data(lists.Shared.Select(gid => new JsonObject { ["gid"] = $"8{gid}", ["portfolio"] = new JsonObject { ["gid"] = gid, ["resource_type"] = "portfolio" } }));
        Asana.Changed[STARRED_PORTFOLIOS] = Data(lists.Starred.Select(gid => new JsonObject { ["gid"] = gid, ["resource_type"] = "portfolio" }));
    }

    /// <summary>
    ///     Has Asana list exactly <paramref name="goals" />, open to its whole workspace, for the calendar year 2026 and with no measure, each of the Asana team named, or a company goal for none, and
    ///     connected to the goals (6…), portfolios (4…), tasks (2…) and projects with the Asana ids given.
    /// </summary>
    public void OfferGoals(params (string Gid, string Name, string? Team, string[] Items)[] goals)
    {
        Asana.Changed[GOALS] = Data(goals.Select(goal => new JsonObject
        {
            ["gid"] = goal.Gid,
            ["name"] = goal.Name,
            ["privacy_setting"] = "public_to_workspace",
            ["is_workspace_level"] = goal.Team is null,
            ["team"] = goal.Team is null ? null : new JsonObject { ["gid"] = $"team-{goal.Team}", ["name"] = goal.Team },
            ["start_on"] = "2026-01-01",
            ["due_on"] = "2026-12-31",
        }));
        foreach ((string gid, string _, string? _, string[] items) in goals)
        {
            Asana.Changed[$"goal_relationships/{gid}"] = Data(items.Select(item => new JsonObject
            {
                ["gid"] = $"{gid}-{item}",
                ["contribution_weight"] = 1,
                ["supporting_resource"] = new JsonObject { ["gid"] = item, ["resource_type"] = TypeOf(item), ["name"] = $"Item {item}" },
            }));
            Asana.Changed[$"memberships/{gid}"] = Data([]);
            Asana.Changed[$"status_updates/{gid}"] = Data([]);
        }
    }

    /// <summary>Adds the members of the JSON object <paramref name="facts" /> to Asana's record of an offered goal.</summary>
    public void DescribeGoal(string gid, string facts)
    {
        JsonObject reply = JsonNode.Parse(Asana.Changed[GOALS])!.AsObject();
        JsonNode record = reply["data"]!.AsArray().Single(goal => goal!["gid"]!.GetValue<string>() == gid)!;
        foreach ((string name, JsonNode? value) in JsonNode.Parse(facts)!.AsObject())
            record[name] = value?.DeepClone();

        Asana.Changed[GOALS] = reply.ToJsonString();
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

    /// <summary>Moves the clock on until the import's view shows <paramref name="isDone" />, and returns that view.</summary>
    public async Task<AsanaImportView> UntilAsync(Func<AsanaImportView, bool> isDone, string failure)
    {
        using DueJobs jobs = new(workspace.Server, JobRunner<CrawlSlice>.Type, JobRunner<ImportSlice>.Type);
        for (int attempt = 0; attempt < MAX_TICKS; attempt++)
        {
            AsanaImportView view = await Import.GetAsync(Ct);
            if (isDone(view))
                return view;

            if (!await jobs.TryRunNextAsync())
            {
                workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
                await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
            }
        }

        Assert.Fail(failure);
        return null!;
    }

    /// <summary>Runs the crawl's and the load's jobs that are due, until none is.</summary>
    private async Task DrainJobsAsync()
    {
        using DueJobs jobs = new(workspace.Server, JobRunner<CrawlSlice>.Type, JobRunner<ImportSlice>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }

    private async Task<bool> HasProjectLeftAsync(long load)
    {
        await using HasanaDbContext db = workspace.Server.OpenDatabase();
        return await db.ImportLoadProjects.AnyAsync(project => project.LoadId == load && !project.IsDone, Ct);
    }

    private async Task<bool> HasPortfolioLeftAsync(long load)
    {
        await using HasanaDbContext db = workspace.Server.OpenDatabase();
        return await db.ImportLoadPortfolios.AnyAsync(portfolio => portfolio.LoadId == load && !portfolio.IsDone, Ct);
    }

    private static string TypeOf(string gid) => gid[0] switch
    {
        '6' => "goal",
        '4' => "portfolio",
        '2' => "task",
        _ => "project",
    };

    private static string Data(IEnumerable<JsonObject> records) => new JsonObject { ["data"] = new JsonArray(records.Cast<JsonNode>().ToArray()) }.ToJsonString();
}
