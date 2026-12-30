using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the dates in Asana's custom fields arrive as.</summary>
public sealed class AsanaDateFieldImportTests(PostgresContainer postgres) : AsanaTeamRowImportTestsBase(postgres)
{
    private const string SETTINGS = """
        "custom_field_settings":[
            {"gid":"1","custom_field":{"gid":"71","name":"Day","type":"date"}},
            {"gid":"2","custom_field":{"gid":"72","name":"Moment","type":"date"}},
            {"gid":"3","custom_field":{"gid":"73","name":"Empty","type":"date"}},
            {"gid":"4","custom_field":{"gid":"74","name":"Sponsors","type":"people"}}]
        """;

    private const string VALUES = """
        "custom_fields":[
            {"gid":"71","name":"Day","date_value":{"date":"2026-01-01","date_time":null},"display_value":"2026-01-01T00:00:00.000Z"},
            {"gid":"72","name":"Moment","date_value":{"date":"2026-01-02","date_time":"2026-01-02T03:30:00.000Z"},"display_value":"2026-01-02T03:30:00.000Z"},
            {"gid":"73","name":"Empty","date_value":null,"display_value":null},
            {"gid":"74","name":"Sponsors","date_value":null,"display_value":"Lina Haddad"}]
        """;

    [Theory]
    [InlineData("America/Los_Angeles", "2026-01-01 19:30", "2026-01-01")]
    [InlineData("Pacific/Kiritimati", "2026-01-02 17:30", "2026-01-02")]
    public async Task A_projects_date_arrives_as_its_day_and_a_portfolios_as_text_with_its_time_in_the_organisations_time_zone(string timeZone, string moment, string day)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(set => set.SetProperty(organisation => organisation.TimeZone, timeZone), Ct);
        Crawl.Asana.Changed["workspaces/100/custom_fields"] = """
            {"data":[{"gid":"71","name":"Day","type":"date"},{"gid":"72","name":"Moment","type":"date"},{"gid":"73","name":"Empty","type":"date"},{"gid":"74","name":"Sponsors","type":"people"}]}
            """;
        Crawl.Describe("1001", $$"""{{{SETTINGS}},{{VALUES}}}""");
        Crawl.Fill("1001", $$"""[{"gid":"2001","name":"Paint","num_subtasks":0,{{VALUES}}}]""");
        Crawl.OfferPortfolios(("4001", "Launches", ["1001", "4002"]), ("4002", "Web", ["1002"]));
        Crawl.DescribePortfolio("4001", $$"""{{{SETTINGS}}}""");
        Crawl.DescribePortfolio("4002", $$"""{{{VALUES}}}""");
        Crawl.OfferGoals(("6001", "Grow", "Art", []));
        Crawl.DescribeGoal("6001", $$"""{{{VALUES}}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        string?[] expected = ["2026-01-01", moment, "Lina Haddad"];
        var ofTask = await db.TaskFieldValues.Where(value => value.Task.AsanaGid == "2001").OrderBy(value => value.CustomField.Position).Select(value => new { value.CustomField.Kind, value.Date, value.Text }).ToListAsync(Ct);
        Assert.Equal([(CustomFieldKind.Date, new DateOnly(2026, 1, 1), null), (CustomFieldKind.Date, day.ParseIsoDate(), null), (CustomFieldKind.Text, null, "Lina Haddad")],
            ofTask.Select(value => (value.Kind, value.Date, value.Text)));
        Assert.Equal(expected, await db.PortfolioFieldValues.Where(value => value.PortfolioItem.ProjectId != null).OrderBy(value => value.PortfolioField.Position).Select(value => value.Text).ToListAsync(Ct));
        Assert.Equal(expected, await db.PortfolioFieldValues.Where(value => value.PortfolioItem.NestedPortfolioId != null).OrderBy(value => value.PortfolioField.Position).Select(value => value.Text).ToListAsync(Ct));
        Assert.Equal($"Day: 2026-01-01\\\nMoment: {moment}\\\nSponsors: Lina Haddad", (await db.Goals.SingleAsync(goal => goal.AsanaGid == "6001", Ct)).Description);
    }
}
