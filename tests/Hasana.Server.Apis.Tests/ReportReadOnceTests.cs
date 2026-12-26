using Hasana.Application.Portfolios;
using Hasana.Application.Reports;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a Report works out which tasks and reviews it counts, and what it tells of those that change meanwhile.</summary>
public sealed class ReportReadOnceTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>More tasks than have their histories read at once.</summary>
    private const int MANY_TASKS = 501;

    private const int MANY_REVIEWS = 1001;

    private static readonly ReportGroupBy BY_TAG = new(ReportGrouping.Tag);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();

    /// <summary>Runs once the tasks have been read, before they are grouped.</summary>
    private readonly BeforeQuery _grouping = new("FROM custom_fields");

    private TestWorkspace _workspace = null!;

    /// <summary>Leads the team and has every task.</summary>
    private TestWorkspace.Member _mona = null!;

    private long _team;
    private long _project;

    private IReportService Reports => _workspace.Server.Api<IReportService>(_mona.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_queries, _grouping)));
        });
        _team = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_team, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _team);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(null)]
    [InlineData(ReportSubjectKind.Team)]
    [InlineData(ReportSubjectKind.Project)]
    [InlineData(ReportSubjectKind.Portfolio)]
    public async Task The_completed_tasks_are_worked_out_once_however_many_there_are(ReportSubjectKind? kind)
    {
        await CompleteManyAsync();
        IPortfolioService portfolios = _workspace.Server.Api<IPortfolioService>(_mona.Browser);
        long portfolio = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _team }, Ct);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolio, AddedProjectIds = [_project] }, Ct);
        ReportQuery query = new() { By = BY_TAG };

        WorkReport report = null!;
        await _queries.OfAsync(async () => report = await (kind switch
        {
            null => Reports.GetMineAsync(query, Ct),
            ReportSubjectKind.Team => Reports.GetTeamAsync(_team, query, Ct),
            ReportSubjectKind.Project => Reports.GetProjectAsync(_project, query, Ct),
            _ => Reports.GetPortfolioAsync(portfolio, query, Ct),
        }));

        Assert.Equal((MANY_TASKS, MANY_TASKS), (report.Tasks.Completed, Assert.Single(report.Breakdown!.Rows).Tasks.Completed));
        Assert.Equal(1, _queries.OfText("closed_at >= "));
    }

    [Fact]
    public async Task The_reviews_are_worked_out_once_however_many_there_are()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch the hero");
        DateTimeOffset asked = HasanaServer.START.AddDays(-1);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.RoundAsks.AddRange(Enumerable.Range(1, MANY_REVIEWS).Select(_ => new RoundAsk { TaskId = task, PersonId = _mona.Id, AskedAt = asked, DueDate = new DateOnly(2026, 12, 20) }));
            await db.SaveChangesAsync(Ct);
        }

        WorkReport report = null!;
        await _queries.OfAsync(async () => report = await Reports.GetProjectAsync(_project, new ReportQuery(), Ct));

        Assert.Equal((MANY_REVIEWS, MANY_REVIEWS), (report.Reviews.Asked, Assert.Single(report.Breakdown!.Rows).Reviews.Asked));
        Assert.Equal(1, _queries.OfText("asked_at >= "));
    }

    [Fact]
    public async Task A_task_reopened_while_the_report_is_read_stays_in_its_row()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch the hero");
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = "Urgent" }, Ct);
        await SetStatusAsync(task, WorkStatus.Done);
        _grouping.Run(() => SetStatusAsync(task, WorkStatus.ToDo));

        WorkReport during = await Reports.GetProjectAsync(_project, new ReportQuery { By = BY_TAG }, Ct);
        WorkReport after = await Reports.GetProjectAsync(_project, new ReportQuery { By = BY_TAG }, Ct);

        ReportRow row = Assert.Single(during.Breakdown!.Rows);
        Assert.Equal((1, "Urgent", 1), (during.Tasks.Completed, row.Name, row.Tasks.Completed));
        Assert.Equal(0, after.Tasks.Completed);
    }

    private Task SetStatusAsync(long task, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = status }, Ct);

    /// <summary>Adds <see cref="MANY_TASKS" /> tasks of Mona's to the project, all completed.</summary>
    private async Task CompleteManyAsync()
    {
        DateTimeOffset given = HasanaServer.START.AddDays(-7);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        db.TaskActivities.AddRange(Enumerable.Range(1, MANY_TASKS).Select(number => new TaskActivity
        {
            At = given,
            Kind = ActivityKind.Assigned,
            TargetId = _mona.Id,
            AssigneeTeamId = _team,
            Task = new TaskItem
            {
                Name = $"Sketch {number}",
                ProjectId = _project,
                Homes = [new TaskHome { ProjectId = _project }],
                CreatedAt = given,
                ClosedAt = given.AddHours(1),
                Status = WorkStatus.Done,
            },
        }));
        await db.SaveChangesAsync(Ct);
    }
}
