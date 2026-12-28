using Hasana.Application.Import;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>The dates, completion, archiving and owner an imported project arrives with, and what a Backlog drops into the Import report.</summary>
public sealed class AsanaPlanImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NO_RECORDS = """{"data":[]}""";

    private const string LINA = """{"owner":{"gid":"600","name":"Lina Haddad"}}""";

    private static readonly DateOnly TODAY = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime);

    private static readonly DateTimeOffset COMPLETED = new(2025, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Asana.Changed["status_updates/1001"] = NO_RECORDS;
        _crawl.Asana.Changed["projects/1001/tasks"] = NO_RECORDS;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Delivery_project_arrives_with_its_dates_its_first_Target_finish_shift_mode_None_and_its_tasks_where_Asana_had_them()
    {
        _crawl.Describe("1001", """{"start_on":"2026-11-01","due_on":"2027-01-31"}""");
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Alpha","due_on":"2026-12-20","resource_subtype":"milestone","num_subtasks":0}]}""";

        ProjectDetail project = await ImportAsync();

        Assert.Equal((ProjectKind.Delivery, new DateOnly(2026, 11, 1), new DateOnly(2027, 1, 31), new DateOnly(2027, 1, 31), false),
            (project.Kind, project.Dates.Start, project.Dates.TargetFinish, project.Dates.FirstTargetFinish, project.Dates.IsMoved));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Project row = await db.Projects.SingleAsync(Ct);
        Assert.Equal(ShiftMode.None, row.ShiftMode);
        Assert.Null(row.CompletedAt);
        Assert.False(row.IsArchived);
        TaskItem milestone = await db.Tasks.SingleAsync(Ct);
        Assert.Equal((true, new DateOnly(2026, 12, 20), null), (milestone.IsMilestone, milestone.DueDate, milestone.OriginalDueDate));
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Fact]
    public async Task A_completed_Delivery_project_arrives_completed_with_its_Asana_date_and_not_archived()
    {
        _crawl.Describe("1001", """{"due_on":"2025-02-28","completed":true,"completed_at":"2025-03-01T10:00:00.000Z"}""");

        ProjectDetail project = await ImportAsync();

        Assert.False(project.Dates.IsLate);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Project row = await db.Projects.SingleAsync(Ct);
        Assert.Equal((COMPLETED, null, false), (row.CompletedAt, row.CompletedById, row.IsArchived));
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Theory]
    [InlineData(ProjectKind.Delivery)]
    [InlineData(ProjectKind.Backlog)]
    public async Task A_project_archived_in_Asana_arrives_archived_whichever_its_kind(ProjectKind kind)
    {
        _crawl.Describe("1001", """{"archived":true}""");

        await ImportAsync(kind);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Project row = await db.Projects.SingleAsync(Ct);
        Assert.Equal(kind, row.Kind);
        Assert.True(row.IsArchived);
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Fact]
    public async Task A_Backlog_drops_its_dates_completion_and_status_updates_and_keeps_its_milestones_as_tasks_each_listed_in_the_report()
    {
        _crawl.Describe("1001", """{"start_on":"2024-11-01","due_on":"2025-02-28","completed":true,"completed_at":"2025-03-01T10:00:00.000Z"}""");
        _crawl.Asana.Changed["status_updates/1001"] = """
            {"data":[{"gid":"7001","title":"Week 12","created_at":"2025-03-20T09:00:00.000Z"},{"gid":"7002","title":"","created_at":"2025-03-13T09:00:00.000Z"}]}
            """;
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Alpha","due_on":"2025-02-10","resource_subtype":"milestone","num_subtasks":0},
            {"gid":"2002","name":"Write copy","due_on":"2025-02-11","num_subtasks":1}]}
            """;
        _crawl.Asana.Changed["tasks/2002/subtasks"] = """{"data":[{"gid":"2003","name":"Beta","resource_subtype":"milestone","num_subtasks":0}]}""";

        await ImportAsync(ProjectKind.Backlog);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Project row = await db.Projects.SingleAsync(Ct);
        Assert.Equal((ProjectKind.Backlog, null, null, null, null), (row.Kind, row.StartDate, row.TargetFinish, row.FirstTargetFinish, row.CompletedAt));
        Assert.True(row.IsArchived);
        List<TaskItem> tasks = await db.Tasks.OrderBy(task => task.AsanaGid).ToListAsync(Ct);
        Assert.Equal([("Alpha", new DateOnly(2025, 2, 10)), ("Write copy", new DateOnly(2025, 2, 11)), ("Beta", null)], tasks.Select(task => (task.Name, task.DueDate)));
        ImportReportView report = await ReportAsync();
        Assert.All(report.Entries, entry => Assert.Equal(("1001", "Spring release"), (entry.SourceGid, entry.SourceName)));
        Assert.Equal(
            [
                (ImportReportKind.StartDateDropped, null, new DateOnly(2024, 11, 1)),
                (ImportReportKind.TargetFinishDropped, null, new DateOnly(2025, 2, 28)),
                (ImportReportKind.CompletionDropped, null, new DateOnly(2025, 3, 1)),
                (ImportReportKind.StatusUpdateDropped, null, new DateOnly(2025, 3, 13)),
                (ImportReportKind.StatusUpdateDropped, "Week 12", new DateOnly(2025, 3, 20)),
                (ImportReportKind.MilestoneMadeTask, "Alpha", new DateOnly(2025, 2, 10)),
                (ImportReportKind.MilestoneMadeTask, "Beta", null),
            ],
            report.Entries.Select(entry => (entry.Kind, entry.Subject, entry.Date)));
    }

    [Theory]
    [InlineData("\"public_to_workspace\"", ItemVisibility.Public, false)]
    [InlineData("\"private_to_team\"", ItemVisibility.Private, false)]
    [InlineData("\"private\"", ItemVisibility.Private, false)]
    [InlineData("\"shared_with_some\"", ItemVisibility.Private, true)]
    [InlineData("null", ItemVisibility.Private, true)]
    public async Task Only_a_project_Asana_shows_its_whole_workspace_arrives_Public_and_an_unknown_setting_is_listed(string setting, ItemVisibility expected, bool isListed)
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email)]);
        _crawl.Describe("1001", $$"""{"privacy_setting":{{setting}},"members":[{"gid":"600","name":"Lina Haddad"}]}""");

        await ImportAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(expected, (await db.Projects.SingleAsync(Ct)).Visibility);
        Assert.Equal(expected == ItemVisibility.Private ? [_lead.Id] : [], await db.ProjectMembers.Select(member => member.PersonId).ToListAsync(Ct));
        Assert.Equal(isListed ? [(ImportReportKind.ProjectPrivacyUnknown, "Spring release")] : [], (await ReportAsync()).Entries.Select(entry => (entry.Kind, entry.SourceName)));
    }

    [Fact]
    public async Task An_Asana_AI_teammate_who_owns_a_private_project_or_is_its_member_becomes_no_person()
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email)]);
        _crawl.Describe("1001", """
            {"privacy_setting":"private","owner":{"gid":"700","resource_type":"agent","name":"Brief writer"},
             "members":[{"gid":"600","resource_type":"user","name":"Lina Haddad"},{"gid":"700","resource_type":"agent","name":"Brief writer"}]}
            """);

        await ImportAsync();

        Assert.Null(await OwnerIdAsync());
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal([_lead.Id], await db.ProjectMembers.Select(member => member.PersonId).ToListAsync(Ct));
        Assert.False(await db.People.AnyAsync(person => person.Name == "Brief writer", Ct));
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Fact]
    public async Task The_Asana_owner_becomes_Project_owner_when_they_work_on_the_teams_projects()
    {
        _crawl.Staff([("600", "Lina H.", _lead.Email)]);
        _crawl.Describe("1001", LINA);

        await ImportAsync();

        Assert.Equal(_lead.Id, await OwnerIdAsync());
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Fact]
    public async Task An_owner_who_leads_a_team_above_becomes_Project_owner()
    {
        long studio = await _workspace.CreateTeamAsync("Studio");
        long art = await TeamIdAsync("Art");
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Teams.Where(team => team.Id == art).ExecuteUpdateAsync(set => set.SetProperty(team => team.ParentId, studio), Ct);

        TestWorkspace.Member above = await _workspace.AddPersonToAsync("Huda Salem", (studio, TeamRole.Lead));
        _crawl.Staff([("600", "Huda Salem", above.Email)]);
        _crawl.Describe("1001", LINA);

        await ImportAsync();

        Assert.Equal(above.Id, await OwnerIdAsync());
        Assert.Empty((await ReportAsync()).Entries);
    }

    [Fact]
    public async Task An_owner_who_is_a_guest_of_the_team_is_listed_and_the_project_has_none()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Nour Aziz", (await TeamIdAsync("Art"), TeamRole.Guest));
        _crawl.Staff([("600", "Nour Aziz", guest.Email)]);
        _crawl.Describe("1001", """{"owner":{"gid":"600","name":"Nour Aziz"}}""");

        await ImportAsync();

        Assert.Null(await OwnerIdAsync());
        Assert.Equal([(ImportReportKind.OwnerDropped, "Nour Aziz")], (await ReportAsync()).Entries.Select(entry => (entry.Kind, entry.Subject)));
    }

    [Fact]
    public async Task An_owner_who_is_not_in_the_team_is_listed_and_the_project_has_none()
    {
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Nour Aziz");
        _crawl.Staff([("600", "Nour Aziz", outsider.Email)]);
        _crawl.Describe("1001", """{"owner":{"gid":"600","name":"Nour Aziz"}}""");

        await ImportAsync();

        Assert.Null(await OwnerIdAsync());
        Assert.Equal([(ImportReportKind.OwnerDropped, "Nour Aziz", null)], (await ReportAsync()).Entries.Select(entry => (entry.Kind, entry.Subject, entry.Date)));
    }

    [Fact]
    public async Task An_owner_Hasana_does_not_know_is_listed_without_a_person_being_made_for_them()
    {
        _crawl.Describe("1001", """{"owner":{"gid":"601","name":"Nour Aziz"}}""");

        await ImportAsync();

        Assert.Null(await OwnerIdAsync());
        Assert.Equal(ImportReportKind.OwnerDropped, Assert.Single((await ReportAsync()).Entries).Kind);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.False(await db.People.AnyAsync(person => person.Email == "nour@example.com", Ct));
    }

    [Fact]
    public async Task A_deactivated_owner_is_listed_and_the_project_has_none()
    {
        _crawl.Staff([("600", "Lina Haddad", _lead.Email)]);
        _crawl.Describe("1001", LINA);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.People.Where(person => person.Id == _lead.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        await ImportAsync();

        Assert.Null(await OwnerIdAsync());
        Assert.Equal(ImportReportKind.OwnerDropped, Assert.Single((await ReportAsync()).Entries).Kind);
    }

    [Fact]
    public async Task An_owner_leaving_the_team_as_the_project_arrives_never_stays_its_owner()
    {
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Nour Aziz", (await TeamIdAsync("Art"), TeamRole.Member));
        _crawl.Staff([("600", "Nour Aziz", member.Email)]);
        _crawl.Describe("1001", LINA);
        await _crawl.CrawlAsync();
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        await using IDbContextTransaction leaving = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {member.Id} FOR UPDATE", Ct);
        await rival.TeamMemberships.Where(membership => membership.PersonId == member.Id).ExecuteDeleteAsync(Ct);

        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        Task<AsanaImportView> loading = _crawl.UntilLoadedAsync();
        await _workspace.WaitForBlockedAsync(1);
        await leaving.CommitAsync(Ct);
        await loading;

        Assert.Null(await OwnerIdAsync());
        Assert.Equal(ImportReportKind.OwnerDropped, Assert.Single((await ReportAsync()).Entries).Kind);
    }

    [Fact]
    public async Task Nobody_is_told_of_a_Target_finish_that_passed_before_the_import_which_still_shows_late()
    {
        _crawl.Describe("1001", """{"due_on":"2026-12-01"}""");

        ProjectDetail project = await ImportAsync();
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        Assert.True(project.Dates.IsLate);
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));

        await SetTargetFinishAsync(project.Id, TODAY.AddDays(1));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(2));
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));
    }

    [Fact]
    public async Task Whether_a_Target_finish_passed_before_the_import_goes_by_the_day_in_the_organisation_time_zone()
    {
        _crawl.Describe("1001", $$"""{"due_on":"{{TODAY:yyyy-MM-dd}}"}""");
        _workspace.Server.Clock.Advance(new DateTimeOffset(TODAY, new TimeOnly(21, 30), TimeSpan.Zero) - _workspace.Server.Clock.GetUtcNow());

        ProjectDetail project = await ImportAsync();
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        Assert.Equal(TODAY, DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime));
        Assert.True(project.Dates.IsLate);
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));
    }

    [Fact]
    public async Task Reopening_a_project_that_arrived_completed_past_its_Target_finish_tells_of_it()
    {
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Nour Aziz", (await TeamIdAsync("Art"), TeamRole.Member));
        _crawl.Describe("1001", """{"due_on":"2025-02-28","completed":true,"completed_at":"2025-03-01T10:00:00.000Z"}""");
        ProjectDetail project = await ImportAsync();
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));

        await member.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = project.Id, IsCompleted = false }, Ct);
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));
        Assert.Equal(0, await _workspace.ToldAsync(member, NoticeKind.PastTargetFinish));
    }

    [Fact]
    public async Task A_Target_finish_that_passes_after_the_import_is_told_of()
    {
        _crawl.Describe("1001", $$"""{"due_on":"{{TODAY:yyyy-MM-dd}}"}""");
        await ImportAsync();
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();
        Assert.Equal(0, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await _workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_lead, NoticeKind.PastTargetFinish));
    }

    /// <summary>Crawls Asana, chooses <paramref name="kind" /> when given, runs the bulk import and reads the one project it brings.</summary>
    private async Task<ProjectDetail> ImportAsync(ProjectKind? kind = null)
    {
        await _crawl.CrawlAsync();
        if (kind is { } chosen)
        {
            long asanaProject = (await _crawl.Import.GetAsync(Ct)).Projects.Single().Id;
            await _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser).ChangeKindAsync(new ProjectKindChoice { ProjectId = asanaProject, Kind = chosen }, Ct);
        }

        await _crawl.LoadEverythingAsync();
        return await ReadProjectAsync();
    }

    private Task<ImportReportView> ReportAsync() => _crawl.Load.GetReportAsync(new ImportReportQuery(), Ct);

    private async Task<ProjectDetail> ReadProjectAsync()
    {
        long project;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            project = await db.Projects.Select(row => row.Id).SingleAsync(Ct);

        return await _lead.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project, IsHeaderOnly = true }, Ct);
    }

    private async Task<long?> OwnerIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Projects.Select(project => project.OwnerId).SingleAsync(Ct);
    }

    private Task SetTargetFinishAsync(long project, DateOnly targetFinish) =>
        _lead.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = project, TargetFinish = new DateUpdate(targetFinish) }, Ct);

    private async Task<long> TeamIdAsync(string name)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == name).Select(team => team.Id).SingleAsync(Ct);
    }
}
