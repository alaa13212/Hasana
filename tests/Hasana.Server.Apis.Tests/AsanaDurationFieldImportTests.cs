using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Asana's duration fields arrive as.</summary>
public sealed class AsanaDurationFieldImportTests(PostgresContainer postgres) : AsanaTeamRowImportTestsBase(postgres)
{
    private const string VALUES = """
        "custom_fields":[
            {"gid":"71","name":"Effort","number_value":1440,"display_value":"24h 00m"},
            {"gid":"72","name":"Budget","number_value":12.5,"display_value":"$12.50"}]
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_projects_duration_arrives_as_one_and_a_portfolios_as_a_number_of_minutes_whose_name_says_so(bool isListedByWorkspace)
    {
        const string effort = """{"gid":"71","name":"Effort","type":"number","format":"duration"}""";
        const string budget = """{"gid":"72","name":"Budget","type":"number","format":"currency"}""";
        string settings = isListedByWorkspace
            ? """{"custom_field_settings":[{"gid":"1","custom_field":{"gid":"71"}},{"gid":"2","custom_field":{"gid":"72"}}]"""
            : $$$"""{"custom_field_settings":[{"gid":"1","custom_field":{{{effort}}}},{"gid":"2","custom_field":{{{budget}}}}]""";
        if (isListedByWorkspace)
            Crawl.Asana.Changed["workspaces/100/custom_fields"] = $$"""{"data":[{{effort}},{{budget}}]}""";
        Crawl.Describe("1001", $$"""{{settings}},{{VALUES}}}""");
        Crawl.Fill("1001", $$"""[{"gid":"2001","name":"Paint","num_subtasks":0,{{VALUES}}}]""");
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        Crawl.DescribePortfolio("4001", settings + "}");
        Crawl.OfferGoals(("6001", "Grow", "Art", []));
        Crawl.DescribeGoal("6001", $$"""{{{VALUES}}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        var ofTask = await db.TaskFieldValues.OrderBy(value => value.CustomField.Position).Select(value => new { value.CustomField.Name, value.CustomField.Kind, value.Number, value.Seconds }).ToListAsync(Ct);
        Assert.Equal([("Effort", CustomFieldKind.Duration, null, 86400), ("Budget", CustomFieldKind.Number, 12.5m, null)], ofTask.Select(value => (value.Name, value.Kind, value.Number, value.Seconds)));
        var ofProject = await db.PortfolioFieldValues.OrderBy(value => value.PortfolioField.Position).Select(value => new { value.PortfolioField.Name, value.PortfolioField.Kind, value.Number }).ToListAsync(Ct);
        Assert.Equal([("Effort (minutes)", CustomFieldKind.Number, 1440m), ("Budget", CustomFieldKind.Number, 12.5m)], ofProject.Select(value => (value.Name, value.Kind, value.Number)));
        Assert.Equal("Effort: 24h 00m\\\nBudget: $12.50", (await db.Goals.SingleAsync(goal => goal.AsanaGid == "6001", Ct)).Description);
    }

    [Fact]
    public async Task A_portfolios_durations_with_long_or_equal_names_keep_the_unit_and_stay_apart()
    {
        string longName = new('a', 200);
        string[] names = [longName, longName, "Effort", "effort", "Effort (minutes)", "Effort (2)"];
        string settings = string.Join(',', names.Select((name, index) => $$$"""{"gid":"{{{index}}}","custom_field":{"gid":"7{{{index}}}","name":"{{{name}}}","type":"number","format":"duration"}}"""));
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        Crawl.DescribePortfolio("4001", $$$"""{"custom_field_settings":[{{{settings}}},{"gid":"9","custom_field":{"gid":"79","name":"Effort (minutes)","type":"number","format":"none"}}]}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(
            [
                new string('a', 190) + " (minutes)", new string('a', 184) + " (2) (minutes)", "Effort (minutes)", "effort (2) (minutes)", "Effort (3) (minutes)", "Effort (2) (2) (minutes)", "Effort (minutes) (2)",
            ],
            await db.PortfolioFields.OrderBy(field => field.Position).Select(field => field.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_duration_that_no_field_holds_is_listed_with_its_task_or_template_and_one_under_a_minute_becomes_a_minute()
    {
        const string settings = """
            {"custom_field_settings":[{"gid":"1","custom_field":{"gid":"71","name":"Effort","type":"number","format":"duration"}},{"gid":"2","custom_field":{"gid":"72","name":"Spent","type":"number","format":"duration"}}]}
            """;
        Crawl.Describe("1001", settings);
        Crawl.Describe("1002", settings);
        string paint = Task(("2001", "Paint"), ("-30", "0.2"));
        Crawl.Fill("1001", $"[{paint},{Task(("2002", "Print"), ("6000001", "12.5"))},{Task(("2003", "Pack"), ("null", "1e300"))}]");
        Crawl.Fill("1002", $"[{paint}]");
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", $$"""{"name":"Make a poster",{{Values("-30", "60")}}}"""));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        var kept = await db.TaskFieldValues.Select(value => new { Task = value.Task.Name, Field = value.CustomField.Name, value.Seconds }).ToListAsync(Ct);
        Assert.Equal([("Paint", "Spent", 60), ("Paint", "Spent", 60), ("Print", "Spent", 780)], kept.Select(value => (value.Task, value.Field, value.Seconds!.Value)).Order());
        IReadOnlyList<ImportReportRow> losses = await Crawl.LossesAsync();
        Assert.Equal([("Pack", "Spent"), ("Paint", "Effort"), ("Paint", "Effort"), ("Print", "Effort")],
            losses.Where(loss => loss.Kind == ImportReportKind.TaskDurationDropped).Select(loss => (loss.Task!.Name, loss.Subject!)).Order());
        ImportReportRow ofTemplate = Assert.Single(losses, loss => loss.Kind == ImportReportKind.TaskTemplateDurationDropped);
        Assert.Equal(("Poster", "Effort"), (ofTemplate.Template, ofTemplate.Subject));

        static string Task((string Gid, string Name) task, (string Effort, string Spent) minutes) =>
            $$"""{"gid":"{{task.Gid}}","name":"{{task.Name}}","num_subtasks":0,{{Values(minutes.Effort, minutes.Spent)}}}""";

        static string Values(string effort, string spent) => $$"""
            "custom_fields":[{"gid":"71","name":"Effort","number_value":{{effort}},"display_value":"x"},{"gid":"72","name":"Spent","number_value":{{spent}},"display_value":"x"}]
            """;
    }
}
