using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a portfolio's Report counts. The clock starts on Tuesday 8 December 2026 at noon.</summary>
public sealed class PortfolioReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private TestWorkspace.Member _omar = null!;
    private long _launches;
    private long _nested;

    private IPortfolioService Portfolios => _cast.Workspace.Server.Api<IPortfolioService>(_cast.Lina.Browser);

    public async ValueTask InitializeAsync()
    {
        (_cast, _omar, _) = await EngineeringCast.StartAsync(postgres);
        _launches = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _cast.ArtId }, Ct);
        _nested = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Spring", TeamId = _cast.ArtId }, Ct);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task It_takes_in_the_projects_in_it_at_any_depth_with_each_task_once_and_whole()
    {
        long backlog = await _cast.Mona.CreateBacklogAsync("Ideas", _cast.ArtId);
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero");
        long other = await _cast.Mona.QuickAddOwnAsync(backlog, "Paint the hero");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = backlog }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [backlog], AddedPortfolioIds = [_nested] }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _nested, AddedProjectIds = [_cast.ProjectId, backlog] }, Ct);
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await CompleteAsync(other);
        await _cast.Workspace.ApproveAsync(task, (_cast.Mona, _cast.Sara));

        WorkReport report = await ReadAsync(_omar, _launches);

        Assert.Equal(("Launches", 2, TimeSpan.FromDays(1), 1), (report.Name, report.Tasks.Completed, report.Tasks.Typical, report.Reviews.Asked));
    }

    [Fact]
    public async Task What_the_reader_may_not_read_is_left_out_and_a_portfolio_they_may_not_read_is_refused()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Hidden", TeamId = _cast.ArtId, Visibility = ItemVisibility.Private }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [secret], AddedPortfolioIds = [hidden] }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, AddedProjectIds = [_cast.ProjectId] }, Ct);
        foreach (long project in new[] { secret, _cast.ProjectId })
            await CompleteAsync(await _cast.Mona.QuickAddOwnAsync(project, "Sketch the hero"));

        Assert.Equal((2, 0), ((await ReadAsync(_cast.Mona, _launches)).Tasks.Completed, (await ReadAsync(_omar, _launches)).Tasks.Completed));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => ReadAsync(_omar, hidden));
    }

    private Task CompleteAsync(long task) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

    private Task<WorkReport> ReadAsync(TestWorkspace.Member reader, long portfolioId) =>
        _cast.Workspace.Server.Api<IReportService>(reader.Browser).GetPortfolioAsync(portfolioId, new ReportPeriodQuery(), Ct);
}
