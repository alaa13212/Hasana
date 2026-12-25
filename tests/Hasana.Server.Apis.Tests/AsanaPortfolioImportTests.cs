using System.Net;
using Hasana.Application.Import;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The portfolios of the crawl: the team each goes to, and how a trial and the bulk import bring them in.</summary>
public sealed class AsanaPortfolioImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;
    private long _games;

    private IAsanaMappingService Mapping => _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _games = await _workspace.CreateTeamAsync("Games");
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"), ("1003", "Lobby", "Games"));
        foreach (string project in new[] { "1001", "1002", "1003" })
            _crawl.Asana.Changed[$"projects/{project}/tasks"] = """{"data":[]}""";
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Each_portfolio_goes_to_the_team_owning_most_of_its_projects_until_an_admin_chooses_another()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "1002", "1003"]), ("4002", "Tied", ["1001", "1003"]), ("4003", "Empty", []), ("4004", "Shelved", ["1001"]));
        _crawl.DescribePortfolio("4004", """{"archived":true}""");
        await _crawl.CrawlAsync();

        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal([("Empty", null), ("Launches", "Art"), ("Tied", null)], view.Portfolios.Select(row => (row.Name, row.TeamName)));
        Assert.Equal(3, view.PortfolioCount);

        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await ProjectIdAsync("Old site"), TeamId = _games }, Ct);
        Assert.Equal("Games", (await RowAsync("Launches")).TeamName);

        await ChooseTeamAsync("Tied", _games);
        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await ProjectIdAsync("Lobby"), TeamId = (await RowAsync("Tied")).TeamId }, Ct);
        _crawl.OfferPortfolios(("4002", "Tied anew", ["1001", "1002"]));
        await _crawl.CrawlAgainAsync();
        Assert.Equal([("Tied anew", "Games")], (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName)));
    }

    [Fact]
    public async Task A_crawl_that_changes_only_what_a_portfolio_lists_reaches_an_admin_watching_the_mapping()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await _crawl.CrawlAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, signal.SignalAsync);
        await signal.DrainAsync();

        _crawl.OfferPortfolios(("4001", "Launches", []));
        await _crawl.CrawlAgainAsync();

        await signal.WaitAsync();
        Assert.Null((await RowAsync("Launches")).TeamName);
    }

    [Fact]
    public async Task Only_a_workspace_admin_sees_the_portfolio_rows_and_changes_a_team_of_one_while_the_import_is_open()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001"]), ("4002", "Shelved", []));
        _crawl.DescribePortfolio("4002", """{"archived":true}""");
        await _crawl.CrawlAsync();
        long launches = (await RowAsync("Launches")).PortfolioId;
        IAsanaMappingService lead = _workspace.Server.Api<IAsanaMappingService>(_lead.Browser);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        long shelved = await db.AsanaPortfolios.Where(portfolio => portfolio.IsArchived).Select(portfolio => portfolio.Id).SingleAsync(Ct);

        AsanaMappingView ofLead = await lead.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((0, 0), (ofLead.Portfolios.Count, ofLead.PortfolioCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => lead.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = _games }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _workspace.Server.Api<IImportLoadService>(_lead.Browser).GetPortfoliosWithoutTeamAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = TestWorkspace.UNKNOWN_ID, TeamId = _games }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = shelved, TeamId = _games }, Ct));

        ChangeSignal onAdmin = new();
        await using (await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, onAdmin.SignalAsync))
        {
            await ChooseTeamAsync("Launches", _games);
            await onAdmin.WaitAsync();
        }

        await _crawl.Import.CloseImportAsync(Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportClosed, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = _games }, Ct));
    }

    [Fact]
    public async Task An_import_waits_for_a_team_only_for_the_portfolios_it_would_bring_in()
    {
        _crawl.OfferPortfolios(("4001", "Tied", ["1001", "1003"]), ("4002", "Empty", []), ("4003", "Shelved", []));
        _crawl.DescribePortfolio("4003", """{"archived":true}""");
        await _crawl.CrawlAsync();
        ImportLoadForm lobby = await TrialAsync("Lobby");
        ImportLoadForm site = await TrialAsync("Old site");

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportPortfoliosHaveNoTeam, () => _crawl.Load.StartAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportPortfoliosHaveNoTeam, () => _crawl.Load.StartAsync(lobby, Ct));
        Assert.Equal(["Empty", "Tied"], await _crawl.Load.GetPortfoliosWithoutTeamAsync(Bulk(), Ct));
        Assert.Equal(["Tied"], await _crawl.Load.GetPortfoliosWithoutTeamAsync(lobby, Ct));
        Assert.Empty(await _crawl.Load.GetPortfoliosWithoutTeamAsync(site, Ct));

        await LoadTrialAsync(site);
        await _crawl.Load.RemoveTrialAsync(Ct);
        await ChooseTeamAsync("Tied", _games);
        await ChooseTeamAsync("Empty", _games);
        Assert.Equal(2, (await _crawl.LoadEverythingAsync()).Load!.Added.Portfolios);
    }

    [Fact]
    public async Task The_bulk_import_brings_every_portfolio_with_what_it_lists_and_reports_what_it_leaves_out()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1002", "4002", "1001", "1099", "4004"]), ("4002", "Web", ["1001"]), ("4003", "Empty", []), ("4004", "Shelved", ["1001"]), ("4005", "Archive", ["1002"]));
        _crawl.DescribePortfolio("4001", """{"created_at":"2025-02-03T09:00:00.000Z"}""");
        _crawl.DescribePortfolio("4004", """{"archived":true}""");
        _crawl.DescribePortfolio("4005", """{"archived":true}""");
        await _crawl.CrawlAsync();
        await ChooseTeamAsync("Empty", _games);

        AsanaImportView view = await _crawl.LoadEverythingAsync();

        Assert.Equal(3, view.Load!.Added.Portfolios);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<Portfolio> portfolios = await db.Portfolios.Include(portfolio => portfolio.Team).OrderBy(portfolio => portfolio.Name).ToListAsync(Ct);
        Assert.Equal([("Empty", "Games"), ("Launches", "Art"), ("Web", "Art")], portfolios.Select(portfolio => (portfolio.Name, portfolio.Team.Name)));
        Assert.All(portfolios, portfolio => Assert.Equal(ItemVisibility.Public, portfolio.Visibility));
        Assert.Equal(new DateTimeOffset(2025, 2, 3, 9, 0, 0, TimeSpan.Zero), portfolios[1].CreatedAt);
        PortfolioDetail launches = await OpenAsync("Launches");
        Assert.Equal(["Old site", "Spring release"], launches.Projects.Select(row => row.Name));
        Assert.Equal(["Web"], launches.Portfolios.Select(row => row.Name));
        Assert.Empty((await OpenAsync("Empty")).Projects);
        Assert.Equal(
            [("Archive", ImportReportKind.PortfolioArchived, null), ("Launches", ImportReportKind.PortfolioItemDropped, "Item 1099"), ("Launches", ImportReportKind.PortfolioItemDropped, "Item 4004")],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
    }

    [Fact]
    public async Task The_values_of_a_portfolios_items_arrive_as_Portfolio_fields_a_type_Hasana_lacks_as_Text()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]));
        _crawl.DescribePortfolio("4001", """
            {"custom_field_settings":[
                {"gid":"1","custom_field":{"gid":"71","name":"Budget","type":"number"}},
                {"gid":"2","custom_field":{"gid":"72","name":"Priority","type":"enum","enum_options":[{"gid":"721","name":"High"},{"gid":"722","name":"Low"}]}},
                {"gid":"3","custom_field":{"gid":"73","name":"Sponsors","type":"people"}},
                {"gid":"4","custom_field":{"gid":"74","name":"Note","type":"text"}}]}
            """);
        _crawl.Describe("1001", """
            {"custom_fields":[
                {"gid":"71","name":"Budget","number_value":1200.5,"display_value":"1200.5"},
                {"gid":"72","name":"Priority","enum_value":{"gid":"722","name":"Low"},"display_value":"Low"},
                {"gid":"73","name":"Sponsors","people_value":[{"gid":"600","name":"Lina Haddad"}],"display_value":"Lina Haddad"},
                {"gid":"74","name":"Note","text_value":null,"display_value":null},
                {"gid":"99","name":"Elsewhere","text_value":"Not of this portfolio","display_value":"Not of this portfolio"}]}
            """);
        _crawl.DescribePortfolio("4002", """{"custom_fields":[{"gid":"74","name":"Note","text_value":"Ask first","display_value":"Ask first"}]}""");
        await _crawl.CrawlAsync();

        await _crawl.LoadEverythingAsync();

        PortfolioDetail launches = await OpenAsync("Launches");
        Assert.Equal([("Budget", CustomFieldKind.Number), ("Priority", CustomFieldKind.Dropdown), ("Sponsors", CustomFieldKind.Text), ("Note", CustomFieldKind.Text)],
            launches.Fields.Select(field => (field.Name, field.Kind)));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        var values = await db.PortfolioFieldValues.OrderBy(value => value.PortfolioItemId).ThenBy(value => value.PortfolioField.Position)
            .Select(value => new { value.PortfolioField.Name, value.Text, value.Number, Option = value.Option == null ? null : value.Option.Name, IsNested = value.PortfolioItem.NestedPortfolioId != null }).ToListAsync(Ct);
        Assert.Equal([("Budget", null, 1200.5m, null, false), ("Priority", null, null, "Low", false), ("Sponsors", "Lina Haddad", null, null, false), ("Note", "Ask first", null, null, true)],
            values.Select(value => (value.Name, value.Text, value.Number, value.Option, value.IsNested)));
    }

    [Fact]
    public async Task People_outside_the_team_become_read_only_members_of_a_private_portfolio_and_their_lost_editing_is_reported()
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email), ("601", "Nour Aziz", "nour@example.com"), ("602", "Omar Said", "omar@example.com")]);
        _crawl.OfferPortfolios(("4001", "Secret", ["1001"]), ("4002", "Shared", ["1001"]));
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        const string members = """
            {"data":[
                {"gid":"9001","access_level":"admin","member":{"gid":"600","resource_type":"user","name":"Lina Haddad"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}},
                {"gid":"9003","access_level":"editor","member":{"gid":"602","resource_type":"user","name":"Omar Said"}},
                {"gid":"9004","access_level":"editor","member":{"gid":"501","resource_type":"team","name":"Art"}},
                {"gid":"9005","access_level":"viewer","member":{"gid":"502","resource_type":"team","name":"Sales"}}]}
            """;
        _crawl.Asana.Changed["memberships/4001"] = members;
        _crawl.Asana.Changed["memberships/4002"] = members;
        await _crawl.CrawlAsync();

        await _crawl.LoadEverythingAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal([("Secret", "Nour Aziz"), ("Secret", "Omar Said")],
            (await db.PortfolioMembers.OrderBy(member => member.Person.Name).Select(member => new { Portfolio = member.Portfolio.Name, member.Person.Name }).ToListAsync(Ct)).Select(member => (member.Portfolio, member.Name)));
        Assert.Equal(ItemVisibility.Private, (await db.Portfolios.SingleAsync(portfolio => portfolio.Name == "Secret", Ct)).Visibility);
        Assert.Equal(
            [("Secret", ImportReportKind.PortfolioEditingLost, "Omar Said"), ("Secret", ImportReportKind.PortfolioTeamDropped, "Sales"), ("Shared", ImportReportKind.PortfolioEditingLost, "Omar Said")],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
        Assert.False(await db.InboxItems.AnyAsync(item => item.Kind == NoticeKind.AddedToPortfolio, Ct));
    }

    [Fact]
    public async Task A_portfolio_whose_members_Asana_does_not_share_keeps_the_readers_its_record_names_and_reports_the_owners_lost_editing()
    {
        _crawl.OfferPortfolios(("4001", "Secret", ["1001"]), ("4002", "Shared", ["1001"]));
        const string people = """{"owner":{"gid":"602","name":"Omar Said"},"members":[{"gid":"601","name":"Nour Aziz"},{"gid":"602","name":"Omar Said"}]}""";
        _crawl.DescribePortfolio("4001", people);
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        _crawl.DescribePortfolio("4002", people);
        _crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        _crawl.Asana.Errors["memberships/4002"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAsync();

        await _crawl.LoadEverythingAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz", "Omar Said"], await db.PortfolioMembers.OrderBy(member => member.Person.Name).Select(member => member.Person.Name).ToListAsync(Ct));
        Assert.Equal([("Secret", ImportReportKind.PortfolioEditingLost, "Omar Said"), ("Shared", ImportReportKind.PortfolioEditingLost, "Omar Said")],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
    }

    [Fact]
    public async Task Members_refused_to_the_latest_crawl_are_not_read_from_an_older_one()
    {
        _crawl.Staff([("601", "Nour Aziz", "nour@example.com"), ("602", "Omar Said", "omar@example.com")]);
        _crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","members":[{"gid":"601","name":"Nour Aziz"},{"gid":"602","name":"Omar Said"}]}""");
        _crawl.Asana.Changed["memberships/4001"] = """
            {"data":[
                {"gid":"9001","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"602","resource_type":"user","name":"Omar Said"}}]}
            """;
        await _crawl.CrawlAsync();

        _crawl.DescribePortfolio("4001", """{"members":[{"gid":"601","name":"Nour Aziz"}]}""");
        _crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAgainAsync();
        await _crawl.LoadEverythingAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_Asana_team_became_the_team_most_of_its_projects_go_to_or_with_none_crawled_the_one_its_name_matches()
    {
        _crawl.Offer(("1001", "Pipeline", "Sales"), ("1002", "Quotas", "Sales"), ("1003", "Brochure", "Sales"), ("1004", "Lobby", "Lobbies"));
        _crawl.Asana.Changed["projects/1004/tasks"] = """{"data":[]}""";
        _crawl.OfferPortfolios(("4001", "Secret", ["1003"]), ("4002", "Empty", []));
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        _crawl.DescribePortfolio("4002", """{"privacy_setting":"members_only"}""");
        const string teams = """
            {"data":[
                {"gid":"9001","access_level":"viewer","member":{"gid":"501","resource_type":"team","name":"Sales"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"502","resource_type":"team","name":"Art"}},
                {"gid":"9003","access_level":"viewer","member":{"gid":"503","resource_type":"team","name":"Lobbies"}}]}
            """;
        _crawl.Asana.Changed["memberships/4001"] = teams;
        _crawl.Asana.Changed["memberships/4002"] = teams;
        long art = await TeamIdAsync("Art");
        await _crawl.CrawlAsync();
        foreach ((string project, long team) in new[] { ("Pipeline", _games), ("Quotas", _games), ("Brochure", art), ("Lobby", _games) })
            await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await ProjectIdAsync(project), TeamId = team }, Ct);

        await ChooseTeamAsync("Empty", art);
        await _crawl.LoadEverythingAsync();

        Assert.Equal([("Empty", "Lobbies"), ("Empty", "Sales"), ("Secret", "Lobbies"), ("Secret", "Sales")],
            (await PortfolioEntriesAsync()).Where(entry => entry.Kind == ImportReportKind.PortfolioTeamDropped).Select(entry => (entry.SourceName, entry.Subject)).Order());
    }

    [Fact]
    public async Task Someone_removed_from_the_owning_team_as_a_private_portfolio_arrives_becomes_its_member_and_is_reported()
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email)]);
        _crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","owner":{"gid":"600","name":"Lina Haddad"}}""");
        await _crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        ImportSlice slice = await BreakOffAsync("Secret");
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        Task loading = Task.CompletedTask;

        await rival.ChangeHoldingPersonAsync(_lead.Id, async () =>
        {
            await rival.TeamMemberships.Where(membership => membership.PersonId == _lead.Id).ExecuteDeleteAsync(Ct);
            loading = _crawl.RunAsync(slice);
            await _workspace.WaitForBlockedAsync(1);
        });
        await loading;

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(["Lina Haddad"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
        Assert.Equal([(ImportReportKind.PortfolioEditingLost, "Lina Haddad")], (await PortfolioEntriesAsync()).Select(entry => (entry.Kind, entry.Subject)));
    }

    [Fact]
    public async Task A_portfolio_waiting_for_one_of_its_members_holds_none_added_to_Hasana_later()
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email), ("601", "Nour Aziz", "nour@example.com")]);
        _crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        _crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","owner":{"gid":"601","name":"Nour Aziz"},"members":[{"gid":"600","name":"Lina Haddad"}]}""");
        _crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        ImportSlice slice = await BreakOffAsync("Secret");
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        Task loading = Task.CompletedTask;
        List<long> free = new();

        await rival.ChangeHoldingPersonAsync(_lead.Id, async () =>
        {
            loading = _crawl.RunAsync(slice);
            await _workspace.WaitForBlockedAsync(1);
            free = await rival.Database.SqlQuery<long>($"SELECT id FROM people WHERE email = 'nour@example.com' AND id > {_lead.Id} FOR UPDATE SKIP LOCKED").ToListAsync(Ct);
        });
        await loading;

        Assert.Single(free);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_team_of_a_portfolio_stays_while_an_import_runs()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await _crawl.CrawlAsync();
        long launches = (await RowAsync("Launches")).PortfolioId;
        await LoadTrialAsync(await TrialAsync("Spring release"));
        await BreakOffAsync("Launches");

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportRunning, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = _games }, Ct));

        Assert.Equal("Art", (await RowAsync("Launches")).TeamName);
    }

    [Fact]
    public async Task A_trial_brings_the_portfolios_holding_its_projects_at_any_depth_and_goes_with_them()
    {
        _crawl.OfferPortfolios(("4001", "Programme", ["4002", "1003"]), ("4002", "Web", ["1001", "1002"]), ("4003", "Lobbies", ["1003"]), ("4004", "Empty", []), ("4005", "Shelved", ["1001"]), ("4006", "Above shelved", ["4005"]));
        _crawl.DescribePortfolio("4005", """{"archived":true}""");
        await _crawl.CrawlAsync();

        await LoadTrialAsync(await TrialAsync("Spring release"));

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.Equal(["Programme", "Web"], await db.Portfolios.OrderBy(portfolio => portfolio.Name).Select(portfolio => portfolio.Name).ToListAsync(Ct));

        Assert.Equal(["Web"], (await OpenAsync("Programme")).Portfolios.Select(row => row.Name));
        Assert.Equal([("Programme", "Item 1003"), ("Shelved", null), ("Web", "Item 1002")], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Subject)));

        await _crawl.Load.RemoveTrialAsync(Ct);
        await using HasanaDbContext after = _workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await after.Portfolios.CountAsync(Ct), await after.PortfolioItems.CountAsync(Ct), await after.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_later_import_brings_no_portfolio_and_adds_its_project_to_none()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "1002"]), ("4002", "Old things", ["1002"]));
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await _crawl.CrawlAgainAsync();
        await ChooseTeamAsync("Old things", _games);
        await _crawl.LoadEverythingAsync();
        await IncludeOldSiteAsync(isIncluded: true);
        await _crawl.CrawlAgainAsync();

        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Project, ProjectIds = [await ProjectIdAsync("Old site")] }, Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Portfolios.CountAsync(Ct));
        Assert.Equal(["Spring release"], await db.PortfolioItems.Select(item => item.Project!.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_plan_without_portfolios_and_one_Asana_does_not_share_leave_the_import_running()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]));
        _crawl.Asana.Changed["portfolios/4002"] = """{"data":{"gid":"4002","resource_type":"portfolio","name":"Hidden"}}""";
        _crawl.Asana.Errors["portfolios/4002/items"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        Assert.Equal([("Launches", ImportReportKind.PortfolioItemDropped, "Item 4002")], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
        await _crawl.Load.RemoveTrialAsync(Ct);

        _crawl.Asana.Errors["workspaces/100/portfolios"] = HttpStatusCode.PaymentRequired;
        await _crawl.CrawlAgainAsync();

        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).PortfolioCount);
        Assert.Equal((3, 0), ((await _crawl.LoadEverythingAsync()).Load!.Added.Projects, (await _crawl.Import.GetAsync(Ct)).Load!.Added.Portfolios));
    }

    [Fact]
    public async Task A_portfolio_Asana_does_not_share_once_keeps_its_row_and_team_and_is_reported_as_left_out()
    {
        string longName = $"Launches {new string('x', 250)}";
        _crawl.OfferPortfolios(("4001", longName, ["1001", "4002", "1003"]), ("4003", "Hidden", ["1002"]));
        _crawl.Asana.Changed["portfolios/4002"] = """{"data":{"gid":"4002","resource_type":"portfolio","name":"Web"}}""";
        _crawl.Asana.Changed["portfolios/4002/items"] = """{"data":[{"gid":"1003","resource_type":"project","name":"Lobby"}]}""";
        _crawl.Asana.Errors["portfolios/4003/items"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAsync();
        await ChooseTeamAsync(longName, _games);
        await ChooseTeamAsync("Web", await TeamIdAsync("Art"));
        _crawl.Asana.Errors["portfolios/4001/items"] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAgainAsync();

        Assert.Equal([("Hidden", null, true), (longName, "Games", true), ("Web", "Art", true)],
            (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName, row.IsUnavailable)));
        await LoadTrialAsync(await TrialAsync("Spring release"));
        Assert.Equal([("4001", ImportReportKind.PortfolioUnavailable)], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceGid, entry.Kind)));
        await _crawl.Load.RemoveTrialAsync(Ct);
        AsanaImportView view = await _crawl.LoadEverythingAsync();
        Assert.Equal((0, 0), (view.Load!.Added.Portfolios, view.Load.PortfolioCount));
        Assert.Equal([("4001", ImportReportKind.PortfolioUnavailable), ("4002", ImportReportKind.PortfolioUnavailable), ("4003", ImportReportKind.PortfolioUnavailable)],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceGid, entry.Kind)).Order());

        _crawl.Asana.Errors.Clear();
        await _crawl.CrawlAgainAsync();
        Assert.Equal([("Hidden", "Art", false), (longName, "Games", false), ("Web", "Art", false)],
            (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName, row.IsUnavailable)));
    }

    [Fact]
    public async Task Portfolios_holding_each_other_arrive_with_the_loop_cut()
    {
        _crawl.OfferPortfolios(("4001", "Alpha", ["1001", "4002"]), ("4002", "Beta", ["1001", "4001"]));
        await _crawl.CrawlAsync();

        await _crawl.LoadEverythingAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Portfolios.CountAsync(Ct));
        Assert.Equal(1, await db.PortfolioItems.CountAsync(item => item.NestedPortfolioId != null, Ct));
        Assert.Single(await PortfolioEntriesAsync(), entry => entry.Kind == ImportReportKind.PortfolioItemDropped);
    }

    [Fact]
    public async Task A_portfolio_loaded_again_after_its_load_broke_off_arrives_once_and_is_reported_once()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "1099", "4002"]), ("4002", "Web", ["1001"]));
        await _crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));

        await _crawl.RunAsync(await BreakOffAsync("Launches"));

        await using HasanaDbContext check = _workspace.Server.OpenDatabase();
        Assert.True(await check.ImportLoadPortfolios.AllAsync(row => row.IsDone, Ct));
        Assert.Equal(["Launches", "Web"], await check.Portfolios.OrderBy(portfolio => portfolio.Name).Select(portfolio => portfolio.Name).ToListAsync(Ct));
        Assert.Equal(3, await check.PortfolioItems.CountAsync(Ct));
        Assert.Single(await check.ImportReportEntries.Where(entry => entry.SourceGid == "4001").ToListAsync(Ct));
    }

    [Fact]
    public async Task A_load_that_fails_at_a_portfolio_removes_the_portfolios_and_projects_it_added()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]));
        await _crawl.CrawlAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.RawItems.Where(item => item.Kind == RawItemKind.PortfolioItems && item.Gid == "4001").ExecuteUpdateAsync(set => set.SetProperty(item => item.IsStored, false), Ct);

        await _crawl.Load.StartAsync(Bulk(), Ct);
        AsanaImportView view = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, view.Load!.State);
        await using HasanaDbContext after = _workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await after.Portfolios.CountAsync(Ct), await after.Projects.CountAsync(Ct), await after.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task Stopping_a_load_removes_the_portfolios_it_added()
    {
        _crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]), ("4003", "Shelved", []));
        _crawl.DescribePortfolio("4003", """{"archived":true}""");
        await _crawl.CrawlAsync();
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        _workspace.Server.Files.SilentKey = await db.RawItems.Where(item => item.Kind == RawItemKind.PortfolioItems && item.Gid == "4001").Select(item => item.StorageKey).SingleAsync(Ct);
        await _crawl.Load.StartAsync(Bulk(), Ct);
        for (int attempt = 0; attempt < 400 && !await db.Portfolios.AnyAsync(Ct); attempt++)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Equal(["Web"], await db.Portfolios.Select(portfolio => portfolio.Name).ToListAsync(Ct));
        AsanaImportView running = await _crawl.UntilAsync(view => view.Load!.DonePortfolios == 1, "The first portfolio was not counted.");
        Assert.Equal((3, 3, 2), (running.Load!.DoneProjects, running.Load.ProjectCount, running.Load.PortfolioCount));

        await _crawl.Load.StopAsync(Ct);

        Assert.Equal(ImportLoadState.Stopped, (await _crawl.Import.GetAsync(Ct)).Load!.State);
        Assert.Equal((0, 0), (await db.Portfolios.CountAsync(Ct), await db.Projects.CountAsync(Ct)));
    }

    [Fact]
    public async Task The_portfolio_rows_are_read_a_page_at_a_time_and_go_when_another_workspace_is_chosen()
    {
        _crawl.OfferPortfolios(Enumerable.Range(0, AsanaMappingQuery.PAGE_SIZE + 1).Select(number => ($"4{number:000}", $"Portfolio {number:000}", Array.Empty<string>())).ToArray());
        await _crawl.CrawlAsync();

        AsanaMappingView first = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE + 1), (first.Portfolios.Count, first.PortfolioCount));
        Assert.Equal("Portfolio 050", (await Mapping.GetAsync(new AsanaMappingQuery { PortfolioPages = 2 }, Ct)).Portfolios[^1].Name);

        await _crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "200" }, Ct);
        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).PortfolioCount);
    }

    private static ImportLoadForm Bulk() => new() { Kind = ImportLoadKind.Bulk };

    private async Task<ImportLoadForm> TrialAsync(string project) => new() { Kind = ImportLoadKind.Trial, ProjectIds = [await ProjectIdAsync(project)] };

    private async Task LoadTrialAsync(ImportLoadForm form)
    {
        await _crawl.Load.StartAsync(form, Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);
    }

    /// <summary>Makes the finished trial one that runs with only the portfolio <paramref name="name" /> left to load, and returns the slice it waits for.</summary>
    private async Task<ImportSlice> BreakOffAsync(string name)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(load => load.State, ImportLoadState.Running), Ct);
        await db.ImportLoadPortfolios.Where(row => row.Portfolio.Name == name).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsDone, false), Ct);
        return await db.ImportLoads.Select(load => new ImportSlice(load.Id, load.Slice)).SingleAsync(Ct);
    }

    private async Task<long> TeamIdAsync(string name)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == name).Select(team => team.Id).SingleAsync(Ct);
    }

    private async Task<PortfolioMappingRow> RowAsync(string name) => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Single(row => row.Name == name);

    private async Task ChooseTeamAsync(string name, long teamId) =>
        await Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = (await RowAsync(name)).PortfolioId, TeamId = teamId }, Ct);

    private async Task IncludeOldSiteAsync(bool isIncluded) =>
        await _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await ProjectIdAsync("Old site"), IsIncluded = isIncluded }, Ct);

    private async Task<long> ProjectIdAsync(string name) => (await _crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;

    private async Task<PortfolioDetail> OpenAsync(string name)
    {
        IPortfolioService service = _workspace.Server.Api<IPortfolioService>(_workspace.Admin.Browser);
        return await service.GetPortfolioAsync((await service.GetPortfoliosAsync(Ct)).Single(portfolio => portfolio.Name == name).Id, Ct);
    }

    /// <summary>The entries about portfolios in the latest Import report, in its order.</summary>
    private async Task<IReadOnlyList<ImportReportRow>> PortfolioEntriesAsync() =>
        (await _crawl.Load.GetReportAsync(new ImportReportQuery(), Ct)).Entries.Where(entry => entry.SourceGid.StartsWith('4')).ToList();
}
