using System.Net;
using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Import report says of Asana's project templates, forms and rules, none of which a load brings in.</summary>
public sealed class AsanaProjectTemplateReportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string CAMPAIGN = """{"gid":"9001","name":"Campaign","team":{"gid":"501","name":"Art"},"requested_roles":[{"gid":"1","name":"Designer"},{"gid":"2","name":"Writer"}]}""";

    [Fact]
    public async Task Each_project_template_is_listed_with_its_team_roles_and_the_newest_imported_project_made_from_it()
    {
        Crawl.OfferProjectTemplates(("501", "Art", $"[{CAMPAIGN}]"), ("502", "Sales", """[{"gid":"9002","name":"Fair"}]"""));
        Crawl.Describe("1001", """{"created_at":"2026-03-01T09:00:00.000Z","created_from_template":{"gid":"9001","name":"Campaign"}}""");
        Crawl.Describe("1002", """{"created_at":"2026-01-01T09:00:00.000Z","created_from_template":{"gid":"9001","name":"Campaign"}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long spring = await db.Projects.Where(project => project.Name == SPRING).Select(project => project.Id).SingleAsync(Ct);
        IReadOnlyList<ImportReportRow> listed = await Crawl.LossesAsync();
        Assert.Equal([("Campaign", ImportReportKind.ProjectTemplateLeftOut), ("Fair", ImportReportKind.ProjectTemplateLeftOut)], listed.Select(entry => (entry.SourceName, entry.Kind)));
        ImportReportProjectTemplate campaign = listed[0].ProjectTemplate!;
        Assert.Equal(("Art", spring, SPRING), (campaign.TeamName, campaign.ProjectId, campaign.ProjectName));
        Assert.Equal(["Designer", "Writer"], campaign.RoleNames);
        ImportReportProjectTemplate fair = listed[1].ProjectTemplate!;
        Assert.Equal(("Sales", null, 0), (fair.TeamName, fair.ProjectId, fair.RoleNames.Count));
    }

    [Fact]
    public async Task A_deleted_project_leaves_its_template_listed_without_it()
    {
        OfferCampaign();
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.Projects.Where(project => project.Name == SPRING).ExecuteUpdateAsync(set => set.SetProperty(project => project.DeletedAt, Workspace.Server.Clock.GetUtcNow()), Ct);

        ImportReportRow listed = Assert.Single(await Crawl.LossesAsync());

        Assert.Equal(("Campaign", null, null), (listed.SourceName, listed.ProjectTemplate!.ProjectId, listed.ProjectTemplate.ProjectName));
    }

    [Fact]
    public async Task A_later_import_lists_only_the_template_its_own_project_was_made_from()
    {
        Crawl.OfferProjectTemplates(("501", "Art", $$"""[{{CAMPAIGN}},{"gid":"9002","name":"Fair"}]"""));
        Crawl.Describe("1002", """{"created_from_template":{"gid":"9002","name":"Fair"}}""");
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();
        Assert.Equal(["Campaign", "Fair"], (await Crawl.LossesAsync()).Select(entry => entry.SourceName));

        await IncludeOldSiteAsync(isIncluded: true);
        await Crawl.CrawlAgainAsync();
        await Crawl.StartAsync(ImportLoadKind.Project, OLD);
        await Crawl.UntilLoadedAsync();

        Assert.Equal([("Fair", OLD)], (await Crawl.LossesAsync()).Select(entry => (entry.SourceName, entry.ProjectTemplate!.ProjectName!)));
    }

    [Fact]
    public async Task A_team_whose_project_templates_Asana_refuses_is_listed_and_a_plan_without_them_says_nothing()
    {
        Crawl.OfferProjectTemplates(("501", "Art", "[]"), ("502", "Sales", "[]"));
        Crawl.Asana.Errors["project_templates/of/501"] = HttpStatusCode.NotFound;
        Crawl.Asana.Errors["project_templates/of/502"] = HttpStatusCode.PaymentRequired;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        ImportReportRow listed = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.ProjectTemplatesUnavailable, "Art", true), (listed.Kind, listed.Subject, listed.IsAboutWholeLoad));
    }

    [Fact]
    public async Task A_refused_list_of_teams_is_said_once_for_the_whole_load()
    {
        OfferCampaign();
        Crawl.Asana.Errors["workspaces/100/teams"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        ImportReportRow said = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.ProjectTemplateTeamsUnavailable, true), (said.Kind, said.IsAboutWholeLoad));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task A_later_import_says_the_teams_were_refused_only_for_a_project_made_from_a_template(bool isFromTemplate, int listed)
    {
        if (isFromTemplate)
            Crawl.Describe("1002", """{"created_from_template":{"gid":"9002","name":"Fair"}}""");
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();
        Crawl.Asana.Errors["workspaces/100/teams"] = HttpStatusCode.Forbidden;

        await IncludeOldSiteAsync(isIncluded: true);
        await Crawl.CrawlAgainAsync();
        await Crawl.StartAsync(ImportLoadKind.Project, OLD);
        await Crawl.UntilLoadedAsync();

        Assert.Equal(listed, (await Crawl.LossesAsync()).Count(entry => entry.Kind == ImportReportKind.ProjectTemplateTeamsUnavailable));
    }

    [Fact]
    public async Task Every_report_says_once_that_forms_and_rules_are_not_brought_in_and_a_removed_trial_takes_it_along()
    {
        OfferCampaign();
        await Crawl.CrawlAsync();
        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        await Crawl.UntilLoadedAsync();

        ImportReportRow said = Assert.Single((await Crawl.ReportAsync()).Entries, entry => entry.Kind == ImportReportKind.FormsAndRulesLeftOut);
        Assert.True(said.IsAboutWholeLoad);

        await Crawl.Load.RemoveTrialAsync(Ct);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.ImportReportEntries.AnyAsync(Ct));
        Assert.False(await db.Projects.IgnoreQueryFilters().AnyAsync(Ct));
    }

    private void OfferCampaign()
    {
        Crawl.OfferProjectTemplates(("501", "Art", $"[{CAMPAIGN}]"));
        Crawl.Describe("1001", """{"created_from_template":{"gid":"9001","name":"Campaign"}}""");
    }
}
