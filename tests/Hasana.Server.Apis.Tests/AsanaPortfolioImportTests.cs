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
public sealed class AsanaPortfolioImportTests(PostgresContainer postgres) : AsanaTeamRowImportTestsBase(postgres)
{
    [Fact]
    public async Task Each_portfolio_goes_to_the_team_owning_most_of_its_projects_until_an_admin_chooses_another()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "1002", "1003"]), ("4002", "Tied", ["1001", "1003"]), ("4003", "Empty", []), ("4004", "Shelved", ["1001"]));
        Crawl.DescribePortfolio("4004", """{"archived":true}""");
        await Crawl.CrawlAsync();

        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal([("Empty", null), ("Launches", "Art"), ("Tied", null)], view.Portfolios.Select(row => (row.Name, row.TeamName)));
        Assert.Equal(3, view.PortfolioCount);

        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await Crawl.ProjectIdAsync("Old site"), TeamId = Games }, Ct);
        Assert.Equal("Games", (await RowAsync("Launches")).TeamName);

        await ChooseTeamAsync("Tied", Games);
        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await Crawl.ProjectIdAsync("Lobby"), TeamId = (await RowAsync("Tied")).TeamId }, Ct);
        Crawl.OfferPortfolios(("4002", "Tied anew", ["1001", "1002"]));
        await Crawl.CrawlAgainAsync();
        Assert.Equal([("Tied anew", "Games")], (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName)));
    }

    [Fact]
    public async Task A_crawl_that_changes_only_what_a_portfolio_lists_reaches_an_admin_watching_the_mapping()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await Crawl.CrawlAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, signal.SignalAsync);
        await signal.DrainAsync();

        Crawl.OfferPortfolios(("4001", "Launches", []));
        await Crawl.CrawlAgainAsync();

        await signal.WaitAsync();
        Assert.Null((await RowAsync("Launches")).TeamName);
    }

    [Fact]
    public async Task Only_a_workspace_admin_sees_the_portfolio_rows_and_changes_a_team_of_one_while_the_import_is_open()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]), ("4002", "Shelved", []));
        Crawl.DescribePortfolio("4002", """{"archived":true}""");
        await Crawl.CrawlAsync();
        long launches = (await RowAsync("Launches")).PortfolioId;
        IAsanaMappingService lead = Workspace.Server.Api<IAsanaMappingService>(Lead.Browser);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long shelved = await db.AsanaPortfolios.Where(portfolio => portfolio.IsArchived).Select(portfolio => portfolio.Id).SingleAsync(Ct);

        AsanaMappingView ofLead = await lead.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((0, 0), (ofLead.Portfolios.Count, ofLead.PortfolioCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => lead.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = Games }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Workspace.Server.Api<IImportLoadService>(Lead.Browser).GetPortfoliosWithoutTeamAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = TestWorkspace.UNKNOWN_ID, TeamId = Games }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = shelved, TeamId = Games }, Ct));

        ChangeSignal onAdmin = new();
        await using (await Workspace.Server.ChangeFeed(Workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, onAdmin.SignalAsync))
        {
            await ChooseTeamAsync("Launches", Games);
            await onAdmin.WaitAsync();
        }

        await Crawl.Import.CloseImportAsync(Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportClosed, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = Games }, Ct));
    }

    [Fact]
    public async Task An_import_waits_for_a_team_only_for_the_portfolios_it_would_bring_in()
    {
        Crawl.OfferPortfolios(("4001", "Tied", ["1001", "1003"]), ("4002", "Empty", []), ("4003", "Shelved", []));
        Crawl.DescribePortfolio("4003", """{"archived":true}""");
        await Crawl.CrawlAsync();
        ImportLoadForm lobby = await TrialAsync("Lobby");
        ImportLoadForm site = await TrialAsync("Old site");

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportPortfoliosHaveNoTeam, () => Crawl.Load.StartAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportPortfoliosHaveNoTeam, () => Crawl.Load.StartAsync(lobby, Ct));
        Assert.Equal(["Empty", "Tied"], await Crawl.Load.GetPortfoliosWithoutTeamAsync(Bulk(), Ct));
        Assert.Equal(["Tied"], await Crawl.Load.GetPortfoliosWithoutTeamAsync(lobby, Ct));
        Assert.Empty(await Crawl.Load.GetPortfoliosWithoutTeamAsync(site, Ct));

        await LoadTrialAsync(site);
        await Crawl.Load.RemoveTrialAsync(Ct);
        await ChooseTeamAsync("Tied", Games);
        await ChooseTeamAsync("Empty", Games);
        Assert.Equal(2, (await Crawl.LoadEverythingAsync()).Load!.Added.Portfolios);
    }

    [Fact]
    public async Task The_bulk_import_brings_every_portfolio_with_what_it_lists_and_reports_what_it_leaves_out()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1002", "4002", "1001", "1099", "4004"]), ("4002", "Web", ["1001"]), ("4003", "Empty", []), ("4004", "Shelved", ["1001"]), ("4005", "Archive", ["1002"]));
        Crawl.DescribePortfolio("4001", """{"created_at":"2025-02-03T09:00:00.000Z"}""");
        Crawl.DescribePortfolio("4004", """{"archived":true}""");
        Crawl.DescribePortfolio("4005", """{"archived":true}""");
        await Crawl.CrawlAsync();
        await ChooseTeamAsync("Empty", Games);

        AsanaImportView view = await Crawl.LoadEverythingAsync();

        Assert.Equal(3, view.Load!.Added.Portfolios);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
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
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]));
        Crawl.DescribePortfolio("4001", """
            {"custom_field_settings":[
                {"gid":"1","custom_field":{"gid":"71","name":"Budget","type":"number"}},
                {"gid":"2","custom_field":{"gid":"72","name":"Priority","type":"enum","enum_options":[{"gid":"721","name":"High"},{"gid":"722","name":"Low"}]}},
                {"gid":"3","custom_field":{"gid":"73","name":"Sponsors","type":"people"}},
                {"gid":"4","custom_field":{"gid":"74","name":"Note","type":"text"}}]}
            """);
        Crawl.Describe("1001", """
            {"custom_fields":[
                {"gid":"71","name":"Budget","number_value":1200.5,"display_value":"1200.5"},
                {"gid":"72","name":"Priority","enum_value":{"gid":"722","name":"Low"},"display_value":"Low"},
                {"gid":"73","name":"Sponsors","people_value":[{"gid":"600","name":"Lina Haddad"}],"display_value":"Lina Haddad"},
                {"gid":"74","name":"Note","text_value":null,"display_value":null},
                {"gid":"99","name":"Elsewhere","text_value":"Not of this portfolio","display_value":"Not of this portfolio"}]}
            """);
        Crawl.DescribePortfolio("4002", """{"custom_fields":[{"gid":"74","name":"Note","text_value":"Ask first","display_value":"Ask first"}]}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        PortfolioDetail launches = await OpenAsync("Launches");
        Assert.Equal([("Budget", CustomFieldKind.Number), ("Priority", CustomFieldKind.Dropdown), ("Sponsors", CustomFieldKind.Text), ("Note", CustomFieldKind.Text)],
            launches.Fields.Select(field => (field.Name, field.Kind)));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        var values = await db.PortfolioFieldValues.OrderBy(value => value.PortfolioItemId).ThenBy(value => value.PortfolioField.Position)
            .Select(value => new { value.PortfolioField.Name, value.Text, value.Number, Option = value.Option == null ? null : value.Option.Name, IsNested = value.PortfolioItem.NestedPortfolioId != null }).ToListAsync(Ct);
        Assert.Equal([("Budget", null, 1200.5m, null, false), ("Priority", null, null, "Low", false), ("Sponsors", "Lina Haddad", null, null, false), ("Note", "Ask first", null, null, true)],
            values.Select(value => (value.Name, value.Text, value.Number, value.Option, value.IsNested)));
    }

    [Fact]
    public async Task People_outside_the_team_become_read_only_members_of_a_private_portfolio_and_their_lost_editing_is_reported()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com"), ("602", "Omar Said", "omar@example.com")]);
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]), ("4002", "Shared", ["1001"]));
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        const string members = """
            {"data":[
                {"gid":"9001","access_level":"admin","member":{"gid":"600","resource_type":"user","name":"Lina Haddad"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}},
                {"gid":"9003","access_level":"editor","member":{"gid":"602","resource_type":"user","name":"Omar Said"}},
                {"gid":"9004","access_level":"editor","member":{"gid":"501","resource_type":"team","name":"Art"}},
                {"gid":"9005","access_level":"viewer","member":{"gid":"502","resource_type":"team","name":"Sales"}},
                {"gid":"9006","access_level":"editor","member":{"gid":"700","resource_type":"agent","name":"Brief writer"}}]}
            """;
        Crawl.Asana.Changed["memberships/4001"] = members;
        Crawl.Asana.Changed["memberships/4002"] = members;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([("Secret", "Nour Aziz"), ("Secret", "Omar Said")],
            (await db.PortfolioMembers.OrderBy(member => member.Person.Name).Select(member => new { Portfolio = member.Portfolio.Name, member.Person.Name }).ToListAsync(Ct)).Select(member => (member.Portfolio, member.Name)));
        Assert.Equal(ItemVisibility.Private, (await db.Portfolios.SingleAsync(portfolio => portfolio.Name == "Secret", Ct)).Visibility);
        Assert.Equal(
            [("Secret", ImportReportKind.PortfolioEditingLost, "Omar Said"), ("Secret", ImportReportKind.PortfolioTeamDropped, "Sales"), ("Shared", ImportReportKind.PortfolioEditingLost, "Omar Said")],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
        Assert.False(await db.People.AnyAsync(person => person.Name == "Brief writer", Ct));
        Assert.False(await db.InboxItems.AnyAsync(item => item.Kind == NoticeKind.AddedToPortfolio, Ct));
    }

    [Fact]
    public async Task A_portfolio_whose_members_Asana_does_not_share_keeps_the_readers_its_record_names_and_reports_the_owners_lost_editing()
    {
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]), ("4002", "Shared", ["1001"]));
        const string people = """{"owner":{"gid":"602","name":"Omar Said"},"members":[{"gid":"601","name":"Nour Aziz"},{"gid":"602","name":"Omar Said"},{"gid":"700","resource_type":"agent","name":"Brief writer"}]}""";
        Crawl.DescribePortfolio("4001", people);
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        Crawl.DescribePortfolio("4002", people);
        Crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors["memberships/4002"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz", "Omar Said"], await db.PortfolioMembers.OrderBy(member => member.Person.Name).Select(member => member.Person.Name).ToListAsync(Ct));
        Assert.Equal([("Secret", ImportReportKind.PortfolioEditingLost, "Omar Said"), ("Shared", ImportReportKind.PortfolioEditingLost, "Omar Said")],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_Asana_AI_teammate_who_owns_a_portfolio_becomes_no_person_and_no_member(bool isTypeInRecord)
    {
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        string type = isTypeInRecord ? "\"resource_type\":\"agent\"," : string.Empty;
        Crawl.DescribePortfolio("4001", $$"""{"privacy_setting":"members_only","owner":{"gid":"700",{{type}}"name":"Brief writer"} }""");
        if (isTypeInRecord)
            Crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        else
            Crawl.Asana.Changed["memberships/4001"] = """{"data":[{"gid":"9001","access_level":"admin","member":{"gid":"700","resource_type":"agent","name":"Brief writer"}}]}""";
        await Crawl.CrawlAsync();

        Assert.Equal(1, (await Crawl.LoadEverythingAsync()).Load!.Added.Portfolios);

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.PortfolioMembers.AnyAsync(Ct));
        Assert.False(await db.People.AnyAsync(person => person.Name == "Brief writer", Ct));
        Assert.Empty(await PortfolioEntriesAsync());
    }

    [Fact]
    public async Task Members_refused_to_the_latest_crawl_are_not_read_from_an_older_one()
    {
        Crawl.Staff([("601", "Nour Aziz", "nour@example.com"), ("602", "Omar Said", "omar@example.com")]);
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","members":[{"gid":"601","name":"Nour Aziz"},{"gid":"602","name":"Omar Said"}]}""");
        Crawl.Asana.Changed["memberships/4001"] = """
            {"data":[
                {"gid":"9001","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"602","resource_type":"user","name":"Omar Said"}}]}
            """;
        await Crawl.CrawlAsync();

        Crawl.DescribePortfolio("4001", """{"members":[{"gid":"601","name":"Nour Aziz"}]}""");
        Crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_Asana_team_became_the_team_most_of_its_projects_go_to_or_with_none_crawled_the_one_its_name_matches()
    {
        Crawl.Offer(("1001", "Pipeline", "Sales"), ("1002", "Quotas", "Sales"), ("1003", "Brochure", "Sales"), ("1004", "Lobby", "Lobbies"));
        Crawl.Asana.Changed["projects/1004/tasks"] = """{"data":[]}""";
        Crawl.OfferPortfolios(("4001", "Secret", ["1003"]), ("4002", "Empty", []));
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only"}""");
        Crawl.DescribePortfolio("4002", """{"privacy_setting":"members_only"}""");
        const string teams = """
            {"data":[
                {"gid":"9001","access_level":"viewer","member":{"gid":"501","resource_type":"team","name":"Sales"}},
                {"gid":"9002","access_level":"viewer","member":{"gid":"502","resource_type":"team","name":"Art"}},
                {"gid":"9003","access_level":"viewer","member":{"gid":"503","resource_type":"team","name":"Lobbies"}}]}
            """;
        Crawl.Asana.Changed["memberships/4001"] = teams;
        Crawl.Asana.Changed["memberships/4002"] = teams;
        long art = await TeamIdAsync("Art");
        await Crawl.CrawlAsync();
        foreach ((string project, long team) in new[] { ("Pipeline", Games), ("Quotas", Games), ("Brochure", art), ("Lobby", Games) })
            await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await Crawl.ProjectIdAsync(project), TeamId = team }, Ct);

        await ChooseTeamAsync("Empty", art);
        await Crawl.LoadEverythingAsync();

        Assert.Equal([("Empty", "Lobbies"), ("Empty", "Sales"), ("Secret", "Lobbies"), ("Secret", "Sales")],
            (await PortfolioEntriesAsync()).Where(entry => entry.Kind == ImportReportKind.PortfolioTeamDropped).Select(entry => (entry.SourceName, entry.Subject)).Order());
    }

    [Fact]
    public async Task Someone_removed_from_the_owning_team_as_a_private_portfolio_arrives_becomes_its_member_and_is_reported()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email)]);
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","owner":{"gid":"600","name":"Lina Haddad"}}""");
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        await RunAsLeadLeavesAsync(await BreakOffAsync("Secret"));

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Lina Haddad"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
        Assert.Equal([(ImportReportKind.PortfolioEditingLost, "Lina Haddad")], (await PortfolioEntriesAsync()).Select(entry => (entry.Kind, entry.Subject)));
    }

    [Fact]
    public async Task A_portfolio_waiting_for_one_of_its_members_holds_none_added_to_Hasana_later()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com")]);
        Crawl.OfferPortfolios(("4001", "Secret", ["1001"]));
        Crawl.DescribePortfolio("4001", """{"privacy_setting":"members_only","owner":{"gid":"601","name":"Nour Aziz"},"members":[{"gid":"600","name":"Lina Haddad"}]}""");
        Crawl.Asana.Errors["memberships/4001"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        ImportSlice slice = await BreakOffAsync("Secret");
        await using HasanaDbContext rival = Workspace.Server.OpenDatabase();
        Task loading = Task.CompletedTask;
        List<long> free = new();

        await rival.ChangeHoldingPersonAsync(Lead.Id, async () =>
        {
            loading = Crawl.RunAsync(slice);
            await Workspace.WaitForBlockedAsync(1);
            free = await rival.Database.SqlQuery<long>($"SELECT id FROM people WHERE email = 'nour@example.com' AND id > {Lead.Id} FOR UPDATE SKIP LOCKED").ToListAsync(Ct);
        });
        await loading;

        Assert.Single(free);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz"], await db.PortfolioMembers.Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_team_of_a_portfolio_stays_while_an_import_runs()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await Crawl.CrawlAsync();
        long launches = (await RowAsync("Launches")).PortfolioId;
        await LoadTrialAsync(await TrialAsync("Spring release"));
        await BreakOffAsync("Launches");

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportRunning, () => Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = launches, TeamId = Games }, Ct));

        Assert.Equal("Art", (await RowAsync("Launches")).TeamName);
    }

    [Fact]
    public async Task A_trial_brings_the_portfolios_holding_its_projects_at_any_depth_and_goes_with_them()
    {
        Crawl.OfferPortfolios(("4001", "Programme", ["4002", "1003"]), ("4002", "Web", ["1001", "1002"]), ("4003", "Lobbies", ["1003"]), ("4004", "Empty", []), ("4005", "Shelved", ["1001"]), ("4006", "Above shelved", ["4005"]));
        Crawl.DescribePortfolio("4005", """{"archived":true}""");
        await Crawl.CrawlAsync();

        await LoadTrialAsync(await TrialAsync("Spring release"));

        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            Assert.Equal(["Programme", "Web"], await db.Portfolios.OrderBy(portfolio => portfolio.Name).Select(portfolio => portfolio.Name).ToListAsync(Ct));

        Assert.Equal(["Web"], (await OpenAsync("Programme")).Portfolios.Select(row => row.Name));
        Assert.Equal([("Programme", "Item 1003"), ("Shelved", null), ("Web", "Item 1002")], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Subject)));

        await Crawl.Load.RemoveTrialAsync(Ct);
        await using HasanaDbContext after = Workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await after.Portfolios.CountAsync(Ct), await after.PortfolioItems.CountAsync(Ct), await after.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_later_import_brings_no_portfolio_and_adds_its_project_to_none()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "1002"]), ("4002", "Old things", ["1002"]));
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await ChooseTeamAsync("Old things", Games);
        await Crawl.LoadEverythingAsync();
        await IncludeOldSiteAsync(isIncluded: true);
        await Crawl.CrawlAgainAsync();

        await Crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Project, ProjectIds = [await Crawl.ProjectIdAsync("Old site")] }, Ct);
        Assert.Equal(ImportLoadState.Finished, (await Crawl.UntilLoadedAsync()).Load!.State);

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Portfolios.CountAsync(Ct));
        Assert.Equal(["Spring release"], await db.PortfolioItems.Select(item => item.Project!.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_plan_without_portfolios_and_one_Asana_does_not_share_leave_the_import_running()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]));
        Crawl.Asana.Changed["portfolios/4002"] = """{"data":{"gid":"4002","resource_type":"portfolio","name":"Hidden"}}""";
        Crawl.Asana.Errors["portfolios/4002/items"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        Assert.Equal([("Launches", ImportReportKind.PortfolioItemDropped, "Item 4002")], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceName, entry.Kind, entry.Subject)));
        await Crawl.Load.RemoveTrialAsync(Ct);

        Crawl.Asana.Errors["workspaces/100/portfolios"] = HttpStatusCode.PaymentRequired;
        await Crawl.CrawlAgainAsync();

        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).PortfolioCount);
        Assert.Equal((3, 0), ((await Crawl.LoadEverythingAsync()).Load!.Added.Projects, (await Crawl.Import.GetAsync(Ct)).Load!.Added.Portfolios));
    }

    [Fact]
    public async Task Portfolios_shared_with_the_tokens_owner_or_starred_arrive_once_whichever_lists_name_them()
    {
        Crawl.Staff([("601", "Nour Aziz", "nour@example.com")]);
        Crawl.OfferPortfolios(("4001", "Own", ["1001"]), ("4002", "Shared", ["1001", "1002"]), ("4003", "Starred", ["1002"]));
        Crawl.DescribePortfolio("4002", """
            {"privacy_setting":"members_only","custom_field_settings":[{"custom_field":{"gid":"71","name":"Sponsor","type":"text","resource_subtype":"text"}}]}
            """);
        Crawl.Asana.Changed["memberships/4002"] = """{"data":[{"gid":"9001","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}}]}""";
        Crawl.ListPortfolios((["4001"], ["4001", "4002"], ["4001", "4002", "4003"]));

        await Crawl.CrawlAsync();
        foreach (string gid in new[] { "4001", "4002", "4003" })
            Assert.Equal((1, 1, 1), (Crawl.Asana.TimesAsked($"portfolios/{gid}"), Crawl.Asana.TimesAsked($"portfolios/{gid}/items"), Crawl.Asana.TimesAsked($"memberships/{gid}")));
        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([("Own", 1), ("Shared", 2), ("Starred", 1)],
            (await db.Portfolios.OrderBy(portfolio => portfolio.Name).Select(portfolio => new { portfolio.Name, Items = portfolio.Items.Count }).ToListAsync(Ct)).Select(portfolio => (portfolio.Name, portfolio.Items)));
        Assert.Equal(["Sponsor"], await db.PortfolioFields.Where(field => field.Portfolio.Name == "Shared").Select(field => field.Name).ToListAsync(Ct));
        Assert.Equal(["Nour Aziz"], await db.PortfolioMembers.Where(member => member.Portfolio.Name == "Shared").Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Theory]
    [InlineData("portfolio_memberships")]
    [InlineData("favorites")]
    public async Task A_list_of_shared_or_starred_portfolios_refused_from_the_first_crawl_keeps_no_portfolio_gone_from_the_others(string refused)
    {
        Crawl.OfferPortfolios(("4001", "Own", ["1001"]), ("4002", "Gone", ["1001"]));
        Crawl.Asana.Errors[$"workspaces/100/{refused}"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        Assert.Equal(["Gone", "Own"], await NamesAsync());

        Crawl.ListPortfolios((["4001"], [], []));
        await Crawl.CrawlAgainAsync();

        Assert.Equal(["Own"], await NamesAsync());
    }

    [Fact]
    public async Task A_shared_portfolio_keeps_its_row_and_team_while_Asana_refuses_the_list_that_named_it()
    {
        Crawl.OfferPortfolios(("4001", "Own", ["1001"]), ("4002", "Shared", ["1001"]));
        Crawl.ListPortfolios((["4001"], ["4002"], []));
        await Crawl.CrawlAsync();
        await ChooseTeamAsync("Shared", Games);
        Crawl.Asana.Errors["workspaces/100/portfolio_memberships"] = HttpStatusCode.Forbidden;

        await Crawl.CrawlAgainAsync();

        PortfolioMappingRow shared = await RowAsync("Shared");
        Assert.Equal(("Games", false), (shared.TeamName, shared.IsUnavailable));
        Assert.Equal(2, (await Crawl.LoadEverythingAsync()).Load!.Added.Portfolios);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_portfolio_changed_in_Asana_arrives_as_the_crawl_that_read_it_last_found_it_whichever_list_is_refused(bool isOwnListRefusedLater)
    {
        Crawl.OfferPortfolios(("4001", "Old name", ["1001"]));
        Crawl.ListPortfolios((["4001"], ["4001"], []));
        await Crawl.CrawlAsync();
        Crawl.DescribePortfolio("4001", """{"name":"New name","privacy_setting":"members_only"}""");
        Crawl.Asana.Errors["workspaces/100/portfolio_memberships"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();
        if (isOwnListRefusedLater)
        {
            Crawl.Asana.Errors["workspaces/100/portfolios"] = HttpStatusCode.Forbidden;
            await Crawl.CrawlAgainAsync();
        }

        Assert.Equal(["New name"], await NamesAsync());
        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Portfolio portfolio = await db.Portfolios.SingleAsync(Ct);
        Assert.Equal(("New name", ItemVisibility.Private), (portfolio.Name, portfolio.Visibility));
    }

    [Fact]
    public async Task A_portfolio_only_the_shared_list_still_names_arrives_as_that_crawl_found_it()
    {
        Crawl.OfferPortfolios(("4001", "Old name", ["1001"]));
        Crawl.ListPortfolios((["4001"], ["4001"], []));
        await Crawl.CrawlAsync();
        Crawl.DescribePortfolio("4001", """{"name":"New name"}""");
        Crawl.Asana.Errors["workspaces/100/portfolios"] = HttpStatusCode.Forbidden;

        await Crawl.CrawlAgainAsync();

        Assert.Equal(["New name"], await NamesAsync());
    }

    [Fact]
    public async Task A_refused_list_of_portfolios_is_named_and_keeps_the_rows_their_teams_and_what_an_earlier_crawl_read()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        await Crawl.CrawlAsync();
        await ChooseTeamAsync("Launches", Games);
        Crawl.Asana.Errors["workspaces/100/portfolios"] = HttpStatusCode.Forbidden;

        await Crawl.CrawlAgainAsync();

        Assert.Equal([RawItemKind.Portfolios], (await Crawl.Import.GetAsync(Ct)).Crawl.RefusedLists);
        Assert.Equal([("Launches", "Games", false)], (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName, row.IsUnavailable)));
        Assert.Equal(1, (await Crawl.LoadEverythingAsync()).Load!.Added.Portfolios);
    }

    [Fact]
    public async Task A_portfolio_Asana_does_not_share_once_keeps_its_row_and_team_and_is_reported_as_left_out()
    {
        string longName = $"Launches {new string('x', 250)}";
        Crawl.OfferPortfolios(("4001", longName, ["1001", "4002", "1003"]), ("4003", "Hidden", ["1002"]));
        Crawl.Asana.Changed["portfolios/4002"] = """{"data":{"gid":"4002","resource_type":"portfolio","name":"Web"}}""";
        Crawl.Asana.Changed["portfolios/4002/items"] = """{"data":[{"gid":"1003","resource_type":"project","name":"Lobby"}]}""";
        Crawl.Asana.Errors["portfolios/4003/items"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        await ChooseTeamAsync(longName, Games);
        await ChooseTeamAsync("Web", await TeamIdAsync("Art"));
        Crawl.Asana.Errors["portfolios/4001/items"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        Assert.Equal([("Hidden", null, true), (longName, "Games", true), ("Web", "Art", true)],
            (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName, row.IsUnavailable)));
        await LoadTrialAsync(await TrialAsync("Spring release"));
        Assert.Equal([("4001", ImportReportKind.PortfolioUnavailable)], (await PortfolioEntriesAsync()).Select(entry => (entry.SourceGid, entry.Kind)));
        await Crawl.Load.RemoveTrialAsync(Ct);
        AsanaImportView view = await Crawl.LoadEverythingAsync();
        Assert.Equal((0, 0), (view.Load!.Added.Portfolios, view.Load.Portfolios.Count));
        Assert.Equal([("4001", ImportReportKind.PortfolioUnavailable), ("4002", ImportReportKind.PortfolioUnavailable), ("4003", ImportReportKind.PortfolioUnavailable)],
            (await PortfolioEntriesAsync()).Select(entry => (entry.SourceGid, entry.Kind)).Order());

        Crawl.Asana.Errors.Clear();
        await Crawl.CrawlAgainAsync();
        Assert.Equal([("Hidden", "Art", false), (longName, "Games", false), ("Web", "Art", false)],
            (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => (row.Name, row.TeamName, row.IsUnavailable)));
    }

    [Fact]
    public async Task Portfolios_holding_each_other_arrive_with_the_loop_cut()
    {
        Crawl.OfferPortfolios(("4001", "Alpha", ["1001", "4002"]), ("4002", "Beta", ["1001", "4001"]));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Portfolios.CountAsync(Ct));
        Assert.Equal(1, await db.PortfolioItems.CountAsync(item => item.NestedPortfolioId != null, Ct));
        Assert.Single(await PortfolioEntriesAsync(), entry => entry.Kind == ImportReportKind.PortfolioItemDropped);
    }

    [Fact]
    public async Task A_portfolio_loaded_again_after_its_load_broke_off_arrives_once_and_is_reported_once()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "1099", "4002"]), ("4002", "Web", ["1001"]));
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));

        await Crawl.RunAsync(await BreakOffAsync("Launches"));

        await using HasanaDbContext check = Workspace.Server.OpenDatabase();
        Assert.True(await check.ImportLoadPortfolios.AllAsync(row => row.IsDone, Ct));
        Assert.Equal(["Launches", "Web"], await check.Portfolios.OrderBy(portfolio => portfolio.Name).Select(portfolio => portfolio.Name).ToListAsync(Ct));
        Assert.Equal(3, await check.PortfolioItems.CountAsync(Ct));
        Assert.Single(await check.ImportReportEntries.Where(entry => entry.SourceGid == "4001").ToListAsync(Ct));
    }

    [Fact]
    public async Task A_load_that_fails_at_a_portfolio_removes_the_portfolios_and_projects_it_added()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]));
        await Crawl.CrawlAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.RawItems.Where(item => item.Kind == RawItemKind.PortfolioItems && item.Gid == "4001").ExecuteUpdateAsync(set => set.SetProperty(item => item.IsStored, false), Ct);

        await Crawl.Load.StartAsync(Bulk(), Ct);
        AsanaImportView view = await Crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, view.Load!.State);
        await using HasanaDbContext after = Workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0), (await after.Portfolios.CountAsync(Ct), await after.Projects.CountAsync(Ct), await after.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task Stopping_a_load_removes_the_portfolios_it_added()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1001"]), ("4003", "Shelved", []));
        Crawl.DescribePortfolio("4003", """{"archived":true}""");
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Workspace.Server.Files.SilentKey = await db.RawItems.Where(item => item.Kind == RawItemKind.PortfolioItems && item.Gid == "4001").Select(item => item.StorageKey).SingleAsync(Ct);
        await Crawl.Load.StartAsync(Bulk(), Ct);
        for (int attempt = 0; attempt < 400 && !await db.ImportLoadPortfolios.AnyAsync(portfolio => portfolio.IsDone, Ct); attempt++)
        {
            Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Equal(["Web"], await db.Portfolios.Select(portfolio => portfolio.Name).ToListAsync(Ct));
        AsanaImportView running = await Crawl.UntilAsync(view => view.Load!.Portfolios.Done == 1, "The first portfolio was not counted.");
        Assert.Equal((3, 3, 2), (running.Load!.DoneProjects, running.Load.ProjectCount, running.Load.Portfolios.Count));

        await Crawl.Load.StopAsync(Ct);

        Assert.Equal(ImportLoadState.Stopped, (await Crawl.Import.GetAsync(Ct)).Load!.State);
        Assert.Equal((0, 0), (await db.Portfolios.CountAsync(Ct), await db.Projects.CountAsync(Ct)));
    }

    [Fact]
    public async Task The_portfolio_rows_are_read_a_page_at_a_time_and_go_when_another_workspace_is_chosen()
    {
        Crawl.OfferPortfolios(Enumerable.Range(0, AsanaMappingQuery.PAGE_SIZE + 1).Select(number => ($"4{number:000}", $"Portfolio {number:000}", Array.Empty<string>())).ToArray());
        await Crawl.CrawlAsync();

        AsanaMappingView first = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE + 1), (first.Portfolios.Count, first.PortfolioCount));
        Assert.Equal("Portfolio 050", (await Mapping.GetAsync(new AsanaMappingQuery { PortfolioPages = 2 }, Ct)).Portfolios[^1].Name);

        await Crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "200" }, Ct);
        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).PortfolioCount);
    }

    /// <summary>Makes the finished trial one that runs with only the portfolio <paramref name="name" /> left to load, and returns the slice it waits for.</summary>
    private async Task<ImportSlice> BreakOffAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(load => load.State, ImportLoadState.Running), Ct);
        await db.ImportLoadPortfolios.Where(row => row.Portfolio.Name == name).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsDone, false), Ct);
        return await db.ImportLoads.Select(load => new ImportSlice(load.Id, load.Slice)).SingleAsync(Ct);
    }

    private async Task<PortfolioMappingRow> RowAsync(string name) => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Single(row => row.Name == name);

    private async Task<IReadOnlyList<string>> NamesAsync() => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Portfolios.Select(row => row.Name).ToList();

    private async Task ChooseTeamAsync(string name, long teamId) =>
        await Mapping.ChangePortfolioTeamAsync(new PortfolioTeamChoice { PortfolioId = (await RowAsync(name)).PortfolioId, TeamId = teamId }, Ct);

    private async Task<PortfolioDetail> OpenAsync(string name)
    {
        IPortfolioService service = Workspace.Server.Api<IPortfolioService>(Workspace.Admin.Browser);
        return await service.GetPortfolioAsync((await service.GetPortfoliosAsync(Ct)).Single(portfolio => portfolio.Name == name).Id, Ct);
    }

    /// <summary>The entries about portfolios in the latest Import report, in its order.</summary>
    private async Task<IReadOnlyList<ImportReportRow>> PortfolioEntriesAsync() =>
        (await Crawl.Load.GetReportAsync(new ImportReportQuery(), Ct)).Entries.Where(entry => entry.SourceGid.StartsWith('4')).ToList();
}
