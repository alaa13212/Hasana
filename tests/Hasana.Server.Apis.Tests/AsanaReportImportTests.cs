using Hasana.Application.ActivityGrids;
using Hasana.Application.Reports;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which imported tasks a project's Report and its Activity grid count.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaReportImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    [Fact]
    public async Task Tasks_that_came_with_an_assignee_are_left_out_and_ones_first_assigned_in_Hasana_count()
    {
        Crawl.Fill("1001", """
            [{"gid":"2100","name":"Write copy","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"}},
            {"gid":"2101","name":"Film","num_subtasks":0},
            {"gid":"2102","name":"Print","completed":true,"completed_at":"2026-12-07T10:00:00.000Z","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"}},
            {"gid":"2103","name":"Fold","completed":true,"completed_at":"2026-12-07T10:00:00.000Z","num_subtasks":0}]
            """);
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        Dictionary<string, long> tasks;
        long project;
        await using (HasanaDbContext db = Workspace.OpenDatabase())
        {
            tasks = await db.Tasks.ToDictionaryAsync(task => task.AsanaGid!, task => task.Id, Ct);
            project = await db.Projects.Where(item => item.Name == SPRING).Select(item => item.Id).SingleAsync(Ct);
        }

        await Lead.AssignAsync(tasks["2101"], Lead.Id);
        Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        foreach (string gid in new[] { "2100", "2101" })
            await Lead.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = tasks[gid], Status = WorkStatus.Done }, Ct);

        WorkReport report = await Workspace.Server.Api<IReportService>(Lead.Browser).GetProjectAsync(project, new ReportQuery(), Ct);

        Assert.Equal((1, 3), (report.Tasks.Completed, report.LeftOut));
        Assert.Equal(TimeSpan.FromDays(1), TimeSpan.FromHours(Math.Round(report.Tasks.Typical!.Value.TotalHours)));
        ActivityGridView grid = await Workspace.Server.Api<IActivityGridService>(Lead.Browser).GetAsync(new ActivityGridQuery { Subject = new ActivityGridSubject(ActivityGridSubjectKind.Project, project) }, Ct);
        Assert.Equal(2, Assert.Single(grid.Days).Total);
    }
}
