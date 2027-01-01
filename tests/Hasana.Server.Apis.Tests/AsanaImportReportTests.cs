using Hasana.Application.Import;
using Hasana.Application.Refusals;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Import report each load leaves: who reads it, which load it is of and when it goes.</summary>
public sealed class AsanaImportReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Asana.Changed["status_updates/1001"] = """{"data":[]}""";
        _crawl.Describe("1001", """{"due_on":"2027-01-31"}""");
        _crawl.Describe("1002", """{"due_on":"2025-01-31"}""");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Only_a_workspace_admin_reads_the_report_and_it_is_empty_before_any_load()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _workspace.Server.Api<IImportLoadService>(_lead.Browser).GetReportAsync(new ImportReportQuery(), Ct));

        ImportReportView before = await ReportAsync();
        Assert.Null(before.Load);
        Assert.Equal((0, 0, 0), (before.Loads.Count, before.Entries.Count, before.Count));
    }

    private Task<ImportReportView> ReportAsync(long? load = null) => _crawl.Load.GetReportAsync(new ImportReportQuery { LoadId = load }, Ct);
}
