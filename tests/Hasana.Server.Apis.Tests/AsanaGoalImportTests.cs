using System.Net;
using Hasana.Application.Goals;
using Hasana.Application.Import;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The goals of the crawl: the team those of each Asana team go to, and how a trial and the bulk import bring them in.</summary>
public sealed class AsanaGoalImportTests(PostgresContainer postgres) : AsanaGoalImportTestsBase(postgres)
{
    [Fact]
    public async Task The_goals_of_an_Asana_team_go_to_the_team_most_of_its_projects_go_to_else_the_one_its_name_matches_until_an_admin_chooses()
    {
        Crawl.Offer(("1001", "Pipeline", "Sales"), ("1002", "Quotas", "Sales"), ("1003", "Lobby", "Games"));
        Crawl.OfferGoals(("6001", "Sell more", "Sales", []), ("6002", "Sell abroad", "Sales", []), ("6003", "Play more", "games", []), ("6004", "Grow", null, []), ("6005", "Hire", "Recruiting", []));
        await Crawl.CrawlAsync();
        Assert.Equal([("Recruiting", null), ("Sales", null), ("games", "Games")], await TeamsOfRowsAsync());

        foreach (string project in new[] { "Pipeline", "Quotas" })
            await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await Crawl.ProjectIdAsync(project), TeamId = Games }, Ct);
        Assert.Equal([("Recruiting", null), ("Sales", "Games"), ("games", "Games")], await TeamsOfRowsAsync());

        await ChooseTeamAsync("Sales", await TeamIdAsync("Art"));
        Crawl.OfferGoals(("6001", "Sell more", "Sales", []));
        await Crawl.CrawlAgainAsync();
        Assert.Equal([("Sales", "Art")], await TeamsOfRowsAsync());
    }

    [Fact]
    public async Task Only_a_workspace_admin_sees_the_Goal_team_rows_and_changes_a_team_of_one_while_the_import_is_open_and_no_load_runs()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", []));
        await Crawl.CrawlAsync();
        long row = (await RowAsync("Art")).GoalTeamId;
        IAsanaMappingService lead = Workspace.Server.Api<IAsanaMappingService>(Lead.Browser);

        AsanaMappingView ofLead = await lead.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((0, 0), (ofLead.GoalTeams.Count, ofLead.GoalTeamCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => lead.ChangeGoalTeamAsync(Choice(row, Games), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Workspace.Server.Api<IImportLoadService>(Lead.Browser).GetGoalTeamsWithoutTeamAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Mapping.ChangeGoalTeamAsync(Choice(row, TestWorkspace.UNKNOWN_ID), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaTeam, () => Mapping.ChangeGoalTeamAsync(Choice(TestWorkspace.UNKNOWN_ID, Games), Ct));

        ChangeSignal onAdmin = new();
        await using (await Workspace.Server.ChangeFeed(Workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, onAdmin.SignalAsync))
        {
            await ChooseTeamAsync("Art", Games);
            await onAdmin.WaitAsync();
        }

        await Crawl.LoadEverythingAsync();
        await BreakOffAsync("Paint");
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportRunning, () => Mapping.ChangeGoalTeamAsync(Choice(row, Games), Ct));
        await Crawl.Load.StopAsync(Ct);

        await Crawl.Import.CloseImportAsync(Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportClosed, () => Mapping.ChangeGoalTeamAsync(Choice(row, Games), Ct));
    }

    [Fact]
    public async Task An_import_waits_for_a_team_only_for_the_Goal_team_rows_whose_goals_it_would_bring_in()
    {
        Crawl.OfferGoals(("6001", "Hire", "Recruiting", ["1003"]), ("6002", "Invoice", "Billing", []), ("6003", "Grow", null, ["1002"]));
        await Crawl.CrawlAsync();
        ImportLoadForm lobby = await TrialAsync("Lobby");
        ImportLoadForm site = await TrialAsync("Old site");

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportGoalTeamsHaveNoTeam, () => Crawl.Load.StartAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportGoalTeamsHaveNoTeam, () => Crawl.Load.StartAsync(lobby, Ct));
        Assert.Equal(["Billing", "Recruiting"], await Crawl.Load.GetGoalTeamsWithoutTeamAsync(Bulk(), Ct));
        Assert.Equal(["Recruiting"], await Crawl.Load.GetGoalTeamsWithoutTeamAsync(lobby, Ct));
        Assert.Empty(await Crawl.Load.GetGoalTeamsWithoutTeamAsync(site, Ct));

        await LoadTrialAsync(site);
        await Crawl.Load.RemoveTrialAsync(Ct);
        await ChooseTeamAsync("Recruiting", Games);
        await ChooseTeamAsync("Billing", Games);
        Assert.Equal(3, (await Crawl.LoadEverythingAsync()).Load!.Added.Goals);
    }

    [Fact]
    public async Task The_bulk_import_brings_every_goal_to_its_team_or_the_organisation_tells_nobody_and_stamps_them()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", []), ("6002", "Grow", null, ["6001"]), ("6003", "Shine", "Art", []), ("6004", "Loose", "Art", []));
        Crawl.DescribeGoal("6002", """{"team":{"gid":"501","name":"Art"}}""");
        Crawl.DescribeGoal("6003", """{"status":"achieved"}""");
        Crawl.DescribeGoal("6004", """{"team":null,"is_workspace_level":null}""");
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        int told = await db.InboxItems.CountAsync(Ct);

        AsanaImportView view = await Crawl.LoadEverythingAsync();

        Assert.Equal((4, 4, 4), (view.Load!.Added.Goals, view.Load.Goals.Count, view.Load.Goals.Done));
        var goals = await db.Goals.OrderBy(goal => goal.AsanaGid).Select(goal => new { goal.AsanaGid, goal.Name, Team = goal.Team == null ? null : goal.Team.Name, IsStamped = goal.ImportLoadId != null }).ToListAsync(Ct);
        Assert.Equal([("6001", "Paint", "Art", true), ("6002", "Grow", null, true), ("6003", "Shine", "Art", true), ("6004", "Loose", null, true)],
            goals.Select(goal => (goal.AsanaGid!, goal.Name, goal.Team, goal.IsStamped)));
        Assert.Equal(told + 1, await db.InboxItems.CountAsync(Ct));
        Assert.Equal([("Loose", ImportReportKind.GoalTeamMissing, null), ("Shine", ImportReportKind.GoalClosingDayMissing, null)], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_goal_without_a_team_is_listed_as_made_an_Organisation_goal_unless_it_was_a_company_goal_or_goes_to_a_team()
    {
        Crawl.OfferGoals(("6001", "Company", null, []), ("6002", "Loose", null, []), ("6003", "Placed", null, []), ("6004", "Paint", "Art", []));
        Crawl.DescribeGoal("6002", """{"is_workspace_level":false}""");
        Crawl.DescribeGoal("6003", """{"is_workspace_level":false}""");
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        Assert.Equal([("Loose", ImportReportKind.GoalTeamMissing, null), ("Placed", ImportReportKind.GoalTeamMissing, null)], await GoalEntriesAsync());

        ImportSlice left = await BreakOffAsync("Placed");
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.ImportLoadGoals.Where(row => row.Goal.Name == "Placed").ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, Games), Ct);
        await Crawl.RunAsync(left);

        Assert.Equal([("Company", null), ("Loose", null), ("Paint", "Art"), ("Placed", "Games")],
            (await db.Goals.OrderBy(goal => goal.Name).Select(goal => new { goal.Name, Team = goal.Team == null ? null : goal.Team.Name }).ToListAsync(Ct)).Select(goal => (goal.Name, goal.Team)));
        Assert.Equal([("Loose", ImportReportKind.GoalTeamMissing, null)], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_goal_keeps_its_exact_dates_and_one_without_takes_the_goal_year_of_its_newest_update_or_of_the_import()
    {
        IOrganisationSettingsService settings = Workspace.Server.Api<IOrganisationSettingsService>(Workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.GoalYearStartMonth = 4;
        await settings.ChangeAsync(form, Ct);
        Crawl.OfferGoals(("6001", "Own dates", "Art", []), ("6002", "Quarter", "Art", []), ("6003", "End alone", "Art", []), ("6004", "Period", "Art", []), ("6005", "Updated", "Art", []), ("6006", "Bare", "Art", []));
        Crawl.DescribeGoal("6002", """{"start_on":"2026-07-01","due_on":"2026-09-30"}""");
        Crawl.DescribeGoal("6003", """{"start_on":null,"due_on":"2026-02-15"}""");
        Crawl.DescribeGoal("6004", """{"start_on":null,"due_on":null,"time_period":{"gid":"8001","start_on":"2026-04-01","end_on":"2027-03-31","period":"FY"}}""");
        Crawl.DescribeGoal("6005", """{"start_on":null,"due_on":null}""");
        Crawl.DescribeGoal("6006", """{"start_on":null,"due_on":null}""");
        Crawl.Asana.Changed["status_updates/6005"] = """{"data":[{"gid":"7001","status_type":"on_track","created_at":"2025-03-20T09:00:00.000Z"},{"gid":"7002","status_type":"on_track","created_at":"2025-04-02T09:00:00.000Z"},{"gid":"7003","status_type":"on_track","created_at":"2024-05-02T09:00:00.000Z"}]}""";
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        GoalYear year = new(new DateOnly(2026, 4, 1));
        Assert.Equal(
            [
                GoalPeriod.Between(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
                year.PeriodOf(GoalPeriodKind.Quarter, 2),
                GoalPeriod.Between(new DateOnly(2025, 4, 1), new DateOnly(2026, 2, 15)),
                year.PeriodOf(GoalPeriodKind.Year, 1),
                year.Plus(-1).PeriodOf(GoalPeriodKind.Year, 1),
                year.PeriodOf(GoalPeriodKind.Year, 1),
            ],
            (await db.Goals.AsNoTracking().OrderBy(goal => goal.AsanaGid).ToListAsync(Ct)).Select(goal => goal.Period));
        Assert.Equal([("Bare", ImportReportKind.GoalPeriodGiven, null), ("Updated", ImportReportKind.GoalPeriodGiven, null)], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_measure_by_hand_keeps_its_numbers_and_one_Hasana_lacks_arrives_by_hand_at_Asanas_figure_and_is_listed()
    {
        Crawl.OfferGoals(("6001", "Percent", "Art", []), ("6002", "Money", "Art", []), ("6003", "Count", "Art", []), ("6004", "Tasks", "Art", []), ("6005", "Project tasks", "Art", []), ("6006", "Outside", "Art", []),
            ("6007", "Unmeasured", "Art", []), ("6008", "Stuck", "Art", []), ("6009", "Milestones", "Art", []), ("6010", "Average", "Art", []), ("6011", "Sum", "Art", []));
        Measure("6001", """{"unit":"percentage","progress_source":"manual","initial_number_value":0.1,"target_number_value":0.9,"current_number_value":0.555}""");
        Measure("6002", """{"unit":"currency","currency_code":"SAR","progress_source":"manual","initial_number_value":100,"target_number_value":5000,"current_number_value":1200.5}""");
        Measure("6003", """{"unit":"none","progress_source":"manual","initial_number_value":80,"target_number_value":20}""");
        Measure("6004", """{"unit":"percentage","progress_source":"task_completion","current_number_value":0.62,"current_display_value":"62%"}""");
        Measure("6005", """{"unit":"percentage","progress_source":"project_task_completion","initial_number_value":0,"target_number_value":1,"current_number_value":0.25,"current_display_value":"25%"}""");
        Measure("6006", """{"unit":"currency","currency_code":"USD","progress_source":"external","initial_number_value":0,"target_number_value":10,"current_number_value":4,"current_display_value":"$4"}""");
        Measure("6008", """{"unit":"none","progress_source":"manual","initial_number_value":5,"target_number_value":5,"current_number_value":5,"current_display_value":"5"}""");
        Measure("6009", """{"unit":"percentage","progress_source":"project_milestone_completion","current_number_value":0.5}""");
        Measure("6010", """{"unit":"percentage","progress_source":"subgoal_progress","current_number_value":0.5}""");
        Measure("6011", """{"unit":"currency","currency_code":"SAR","progress_source":"subgoal_progress","initial_number_value":0,"target_number_value":900,"current_number_value":300}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal((new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 10, 90), 55.5m), await ProgressAsync("Percent"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Number, "SAR", 100, 5000), 1200.5m), await ProgressAsync("Money"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Number, string.Empty, 80, 20), 80m), await ProgressAsync("Count"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 0, 100), 62m), await ProgressAsync("Tasks"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 0, 100), 25m), await ProgressAsync("Project tasks"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.Number, "USD", 0, 10), 4m), await ProgressAsync("Outside"));
        Assert.Equal((GoalMeasure.NONE, null), await ProgressAsync("Unmeasured"));
        Assert.Equal((GoalMeasure.NONE, null), await ProgressAsync("Stuck"));
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.Milestones), null), await ProgressAsync("Milestones"));
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), null), await ProgressAsync("Average"));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.SubgoalSum, "SAR", 0, 900), null), await ProgressAsync("Sum"));
        GoalValueRow brought = Assert.Single((await Workspace.Server.Api<IGoalProgressService>(Workspace.Admin.Browser).GetProgressAsync(await GoalIdAsync("Money"), Ct)).Values);
        Assert.Equal((null, true), (brought.Person, brought.IsImported));
        Assert.Equal(
            [("Outside", ImportReportKind.GoalMeasuredOutside, "$4"), ("Project tasks", ImportReportKind.GoalMeasuredByProjectTasks, "25%"), ("Stuck", ImportReportKind.GoalByHandDropped, "5"), ("Tasks", ImportReportKind.GoalMeasuredByTasks, "62%")],
            await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_goal_without_a_start_or_target_is_listed_with_how_Asana_measured_it_and_one_of_sub_goals_stays_with_them()
    {
        Crawl.OfferGoals(("6001", "No target", "Art", []), ("6002", "No start", "Art", []), ("6003", "Tasks", "Art", []), ("6004", "Project tasks", "Art", []), ("6005", "Outside", "Art", []), ("6006", "Sum from 0", "Art", []),
            ("6007", "Sum to nothing", "Art", []));
        Measure("6001", """{"unit":"none","progress_source":"manual","initial_number_value":5,"current_number_value":7,"current_display_value":"7"}""");
        Measure("6002", """{"unit":"currency","currency_code":"SAR","progress_source":"manual","target_number_value":50,"current_number_value":8,"current_display_value":"8 SAR"}""");
        Measure("6003", """{"unit":"none","progress_source":"task_completion","current_number_value":3,"current_display_value":"3"}""");
        Measure("6004", """{"unit":"none","progress_source":"project_task_completion","current_number_value":4,"current_display_value":"4"}""");
        Measure("6005", """{"unit":"none","progress_source":"external","current_number_value":6,"current_display_value":"6"}""");
        Measure("6006", """{"unit":"currency","currency_code":"SAR","progress_source":"subgoal_progress","target_number_value":900,"current_number_value":300}""");
        Measure("6007", """{"unit":"currency","currency_code":"SAR","progress_source":"subgoal_progress","current_number_value":300,"current_display_value":"300 SAR"}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        foreach (string dropped in new[] { "No target", "No start", "Tasks", "Project tasks", "Outside" })
            Assert.Equal((GoalMeasure.NONE, null), await ProgressAsync(dropped));
        Assert.Equal((new GoalMeasure(GoalMeasureKind.SubgoalSum, "SAR", 0, 900), null), await ProgressAsync("Sum from 0"));
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), null), await ProgressAsync("Sum to nothing"));
        Assert.Equal(
            [
                ("No start", ImportReportKind.GoalByHandDropped, "8 SAR"), ("No target", ImportReportKind.GoalByHandDropped, "7"), ("Outside", ImportReportKind.GoalByOutsideDropped, "6"),
                ("Project tasks", ImportReportKind.GoalByProjectTasksDropped, "4"), ("Sum to nothing", ImportReportKind.GoalSumMadeAverage, "300 SAR"), ("Tasks", ImportReportKind.GoalByTasksDropped, "3"),
            ],
            await GoalEntriesAsync());
    }

    [Fact]
    public async Task An_owner_who_is_deactivated_or_whom_Hasana_does_not_know_does_not_own_the_goal()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Said", (Games, TeamRole.Lead));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.People.Where(person => person.Id == omar.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, Workspace.Server.Clock.GetUtcNow()), Ct);
        Crawl.Staff([("601", "Omar Said", omar.Email)]);
        Crawl.OfferGoals(("6001", "Play", "Games", []), ("6002", "Paint", "Art", []));
        Crawl.DescribeGoal("6001", """{"owner":{"gid":"601","name":"Omar Said"}}""");
        Crawl.DescribeGoal("6002", """{"owner":{"gid":"699","name":"Gone Long Ago"}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([null, null], await db.Goals.Select(goal => goal.OwnerId).ToListAsync(Ct));
        Assert.Equal([("Paint", ImportReportKind.GoalOwnerDropped, "Gone Long Ago"), ("Play", ImportReportKind.GoalOwnerDropped, "Omar Said")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task An_Asana_team_whose_goals_go_elsewhere_than_its_projects_is_listed_where_it_loses_the_goal()
    {
        long sales = await Workspace.CreateTeamAsync("Sales");
        Crawl.Offer(("1001", "Pipeline", "Sales"), ("1002", "Old site", "Art"), ("1003", "Lobby", "Games"));
        Crawl.OfferGoals(("6001", "Secret", "Sales", []), ("6002", "Open", "Sales", []));
        Crawl.DescribeGoal("6001", """{"privacy_setting":"members_only"}""");
        foreach (string goal in new[] { "6001", "6002" })
            Crawl.Asana.Changed[$"memberships/{goal}"] = """{"data":[{"gid":"9001","access_level":"editor","member":{"gid":"team-Sales","resource_type":"team","name":"Sales"}}]}""";
        await Crawl.CrawlAsync();
        Assert.Equal(sales, (await RowAsync("Sales")).TeamId);
        await ChooseTeamAsync("Sales", await TeamIdAsync("Art"));

        await Crawl.LoadEverythingAsync();

        Assert.Equal([("Open", ImportReportKind.GoalEditingLost, "Sales"), ("Secret", ImportReportKind.GoalSharedTeamDropped, "Sales")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task The_owner_stays_only_where_Hasana_lets_them_own_the_goal()
    {
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Said", (Games, TeamRole.Member));
        TestWorkspace.Member huda = await Workspace.AddPersonToAsync("Huda Noor", (Games, TeamRole.Guest));
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Omar Said", omar.Email), ("602", "Huda Noor", huda.Email)]);
        Crawl.OfferGoals(("6001", "Paint", "Art", []), ("6002", "Play", "Art", []), ("6003", "Grow", null, []), ("6004", "Host", null, []));
        foreach ((string goal, string owner) in new[] { ("6001", """{"gid":"600","name":"Lina Haddad"}"""), ("6002", """{"gid":"601","name":"Omar Said"}"""), ("6003", """{"gid":"601","name":"Omar Said"}"""), ("6004", """{"gid":"602","name":"Huda Noor"}""") })
            Crawl.DescribeGoal(goal, $$"""{"owner":{{owner}}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        var owners = await db.Goals.OrderBy(goal => goal.AsanaGid).Select(goal => new { goal.Name, Owner = goal.Owner == null ? null : goal.Owner.Name }).ToListAsync(Ct);
        Assert.Equal([("Paint", "Lina Haddad"), ("Play", null), ("Grow", "Omar Said"), ("Host", null)], owners.Select(goal => (goal.Name, goal.Owner)));
        Assert.Equal([("Grow", ImportReportKind.GoalEditingLost, "Omar Said"), ("Host", ImportReportKind.GoalOwnerDropped, "Huda Noor"), ("Play", ImportReportKind.GoalOwnerDropped, "Omar Said")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_goal_not_open_to_the_workspace_is_private_with_its_members_as_Goal_members_and_lost_editing_is_listed()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com"), ("602", "Omar Said", "omar@example.com")]);
        Crawl.OfferGoals(("6001", "Secret", "Art", []), ("6002", "Shared", "Art", []), ("6003", "Hidden growth", null, []), ("6004", "Unshared", "Art", []));
        const string members = """
            {"data":[
                {"gid":"9001","access_level":"admin","member":{"gid":"600","resource_type":"user","name":"Lina Haddad"}},
                {"gid":"9002","access_level":"commenter","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}},
                {"gid":"9003","access_level":"editor","member":{"gid":"602","resource_type":"user","name":"Omar Said"}},
                {"gid":"9004","access_level":"editor","member":{"gid":"team-Art","resource_type":"team","name":"Art"}},
                {"gid":"9005","access_level":"viewer","member":{"gid":"502","resource_type":"team","name":"Sales"}},
                {"gid":"9006","access_level":"editor","member":{"gid":"700","resource_type":"agent","name":"Brief writer"}}]}
            """;
        foreach (string goal in new[] { "6001", "6002", "6003" })
            Crawl.Asana.Changed[$"memberships/{goal}"] = members;
        foreach (string goal in new[] { "6001", "6003", "6004" })
            Crawl.DescribeGoal(goal, """{"privacy_setting":"members_only","followers":[{"gid":"601","name":"Nour Aziz"},{"gid":"700","resource_type":"agent","name":"Brief writer"}]}""");
        Crawl.Asana.Errors["memberships/6004"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([("6001", ItemVisibility.Private), ("6002", ItemVisibility.Public), ("6003", ItemVisibility.Private), ("6004", ItemVisibility.Private)],
            (await db.Goals.OrderBy(goal => goal.AsanaGid).Select(goal => new { goal.AsanaGid, goal.Visibility }).ToListAsync(Ct)).Select(goal => (goal.AsanaGid!, goal.Visibility)));
        Assert.Equal([("Hidden growth", "Nour Aziz"), ("Hidden growth", "Omar Said"), ("Secret", "Nour Aziz"), ("Secret", "Omar Said"), ("Unshared", "Nour Aziz")],
            (await db.GoalMembers.OrderBy(member => member.Goal.Name).ThenBy(member => member.Person.Name).Select(member => new { Goal = member.Goal.Name, member.Person.Name }).ToListAsync(Ct)).Select(member => (member.Goal, member.Name)));
        Assert.Equal(
            [
                ("Hidden growth", ImportReportKind.GoalEditingLost, "Omar Said"), ("Hidden growth", ImportReportKind.GoalSharedTeamDropped, "Art"), ("Hidden growth", ImportReportKind.GoalSharedTeamDropped, "Sales"),
                ("Secret", ImportReportKind.GoalEditingLost, "Omar Said"), ("Secret", ImportReportKind.GoalSharedTeamDropped, "Sales"), ("Shared", ImportReportKind.GoalEditingLost, "Omar Said"),
            ],
            await GoalEntriesAsync());
        Assert.False(await db.People.AnyAsync(person => person.Name == "Brief writer", Ct));
        Assert.False(await db.InboxItems.AnyAsync(item => item.GoalId != null, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_Asana_AI_teammate_who_owns_a_goal_becomes_no_person_and_the_goal_has_no_owner(bool isTypeInRecord)
    {
        Crawl.OfferGoals(("6001", "Secret", "Art", []));
        string type = isTypeInRecord ? "\"resource_type\":\"agent\"," : string.Empty;
        Crawl.DescribeGoal("6001", $$"""{"privacy_setting":"members_only","owner":{"gid":"700",{{type}}"name":"Brief writer"} }""");
        if (isTypeInRecord)
            Crawl.Asana.Errors["memberships/6001"] = HttpStatusCode.Forbidden;
        else
            Crawl.Asana.Changed["memberships/6001"] = """{"data":[{"gid":"9001","access_level":"admin","member":{"gid":"700","resource_type":"agent","name":"Brief writer"}}]}""";
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Null((await db.Goals.SingleAsync(Ct)).OwnerId);
        Assert.False(await db.GoalMembers.AnyAsync(Ct));
        Assert.False(await db.People.AnyAsync(person => person.Name == "Brief writer", Ct));
        Assert.Empty(await GoalEntriesAsync());
    }

    [Fact]
    public async Task Custom_field_values_are_lines_at_the_end_of_the_description()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", []), ("6002", "Bare", "Art", []), ("6003", "Long", "Art", []));
        const string fields = """
            "custom_fields":[
                {"gid":"71","name":"Priority","display_value":"High"},
                {"gid":"72","name":"Empty","display_value":null},
                {"gid":"73","name":"Budget","display_value":"1200"}]
            """;
        Crawl.DescribeGoal("6001", $$"""{"notes":"Use *all* colours.\nThen rest.",{{fields}}}""");
        Crawl.DescribeGoal("6002", $$"""{{{fields}}}""");
        Crawl.DescribeGoal("6003", $$"""{"notes":"{{new string('x', TaskItem.MAX_DESCRIPTION_LENGTH)}}",{{fields}}}""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        List<string> descriptions = await db.Goals.OrderBy(goal => goal.AsanaGid).Select(goal => goal.Description).ToListAsync(Ct);
        Assert.Equal("Use \\*all\\* colours.\\\nThen rest.\n\nPriority: High\\\nBudget: 1200", descriptions[0]);
        Assert.Equal("Priority: High\\\nBudget: 1200", descriptions[1]);
        Assert.EndsWith("x\n\nPriority: High\\\nBudget: 1200", descriptions[2]);
        Assert.Equal(TaskItem.MAX_DESCRIPTION_LENGTH, descriptions[2].Length);
    }

    [Fact]
    public async Task A_trial_brings_the_goals_its_projects_and_portfolios_are_connected_to_and_those_above_and_goes_with_them()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]), ("4002", "Shelved", ["1001"]));
        Crawl.DescribePortfolio("4002", """{"archived":true}""");
        Crawl.OfferGoals(("6001", "Of project", "Art", ["1001"]), ("6002", "Of portfolio", "Games", ["4001"]), ("6003", "Above", null, ["6001", "6004"]), ("6004", "Top", null, ["6003"]), ("6005", "Elsewhere", "Art", ["1002"]),
            ("6006", "Of shelved", "Art", ["4002"]), ("6007", "Below", "Art", []), ("6008", "Unconnected", "Recruiting", []), ("6009", "Of task", "Art", ["2001"]));
        Crawl.Asana.Changed["goal_relationships/6001"] = """{"data":[{"gid":"1","contribution_weight":0,"supporting_resource":{"gid":"1001","resource_type":"project"}},{"gid":"2","supporting_resource":{"gid":"6007","resource_type":"goal"}}]}""";
        await Crawl.CrawlAsync();

        await LoadTrialAsync(await TrialAsync("Spring release"));

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Above", "Of portfolio", "Of project", "Top"], await db.Goals.OrderBy(goal => goal.Name).Select(goal => goal.Name).ToListAsync(Ct));
        long own = await Workspace.Server.Api<IGoalService>(Lead.Browser).CreateGoalAsync(new NewGoalForm { Name = "Made here", TeamId = await TeamIdAsync("Art"), Period = new GoalYear(new DateOnly(2026, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);
        ChangeSignal onList = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Workspace.Admin.Browser).WatchAsync(LiveItem.GoalList, onList.SignalAsync);
        await onList.DrainAsync();

        await Crawl.Load.RemoveTrialAsync(Ct);

        await onList.WaitAsync();
        Assert.Equal([own], await db.Goals.Select(goal => goal.Id).ToListAsync(Ct));
        Assert.Equal((0, 0), (await db.ImportReportEntries.CountAsync(Ct), await db.ImportLoadGoals.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_later_import_brings_no_goal()
    {
        Crawl.OfferGoals(("6001", "Tidy", "Art", ["1002"]));
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();
        await IncludeOldSiteAsync(isIncluded: true);
        Crawl.OfferGoals(("6001", "Tidy", "Art", ["1002"]), ("6002", "Tidier", "Recruiting", ["1002"]));
        await Crawl.CrawlAgainAsync();

        await Crawl.StartAsync(ImportLoadKind.Project, "Old site");
        AsanaImportView view = await Crawl.UntilLoadedAsync();

        Assert.Equal((ImportLoadState.Finished, 0), (view.Load!.State, view.Load.Goals.Count));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Tidy"], await db.Goals.Select(goal => goal.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_crawl_holds_each_goal_with_its_connections_members_and_Status_updates_and_a_plan_without_goals_has_none()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", ["1001"]));
        Crawl.Asana.Changed["status_updates/6001"] = """{"data":[{"gid":"7001","title":"Going well","likes":[{"gid":"1","user":{"gid":"600","name":"Lina Haddad"}}]}]}""";
        await Crawl.CrawlAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["shared/goals.json", "shared/goals/6001/connections.json", "shared/goals/6001/members.json", "shared/goals/6001/status_updates.json"],
            (await db.RawItems.Where(item => item.Path.StartsWith("shared/goals")).Select(item => item.Path).ToListAsync(Ct)).Order(StringComparer.Ordinal));
        Assert.Equal(1, Crawl.Asana.TimesAsked("goal_relationships/6001"));

        Crawl.Asana.Errors["workspaces/100/goals"] = HttpStatusCode.PaymentRequired;
        await Crawl.CrawlAgainAsync();

        AsanaImportView view = await Crawl.LoadEverythingAsync();
        Assert.Equal((1, 0, 3), (view.Crawl.RefusedItems, view.Load!.Added.Goals, view.Load.Added.Projects));
        Assert.Empty(view.Crawl.RefusedLists);
        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).GoalTeamCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_refused_list_of_goals_keeps_the_Goal_team_rows_their_teams_and_what_an_earlier_crawl_read(HttpStatusCode answer)
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", ["1001"]));
        Crawl.DescribeGoal("6001", """{"privacy_setting":"members_only"}""");
        Crawl.Asana.Changed["memberships/6001"] = """{"data":[{"gid":"9001","access_level":"viewer","member":{"gid":"601","resource_type":"user","name":"Nour Aziz"}}]}""";
        await Crawl.CrawlAsync();
        await ChooseTeamAsync("Art", Games);
        Crawl.Asana.Errors["workspaces/100/goals"] = answer;

        await Crawl.CrawlAgainAsync();

        Assert.Equal([RawItemKind.Goals], (await Crawl.Import.GetAsync(Ct)).Crawl.RefusedLists);
        Assert.Equal([("Art", "Games")], await TeamsOfRowsAsync());
        await LoadTrialAsync(await TrialAsync("Spring release"));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["Nour Aziz"], await db.GoalMembers.Select(member => member.Person.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_teams_chosen_for_Goal_team_rows_outlast_a_deleted_Raw_crawl_and_a_refused_list()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", []));
        await Crawl.CrawlAsync();
        await ChooseTeamAsync("Art", Games);
        await Crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        Crawl.Asana.Errors["workspaces/100/goals"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        Assert.Equal([("Art", "Games")], await TeamsOfRowsAsync());
        Assert.Equal(0, (await Crawl.LoadEverythingAsync()).Load!.Added.Goals);
    }

    [Fact]
    public async Task A_list_of_goals_over_several_pages_is_read_whole_and_one_refused_after_its_first_page_counts_as_refused()
    {
        const string goals = "workspaces/100/goals";
        Crawl.OfferGoals(("6002", "Second", "Art", []));
        string second = Crawl.Asana.Changed[goals];
        Crawl.OfferGoals(("6001", "First", "Art", []));
        Crawl.Asana.Changed[goals] = Crawl.Asana.Changed[goals][..^1] + ""","next_page":{"offset":"p2"}}""";
        Crawl.Asana.Changed[$"{goals}?offset=p2"] = second;
        Crawl.Asana.Errors[$"{goals}?offset=p2"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        AsanaImportView refused = await Crawl.Import.GetAsync(Ct);
        Assert.Equal([RawItemKind.Goals], refused.Crawl.RefusedLists);
        Assert.Empty(await TeamsOfRowsAsync());

        Crawl.Asana.Errors.Clear();
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();

        Assert.Empty((await Crawl.Import.GetAsync(Ct)).Crawl.RefusedLists);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(["First", "Second"], await db.Goals.OrderBy(goal => goal.Name).Select(goal => goal.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task Stopping_a_load_removes_the_goals_it_added()
    {
        Crawl.OfferGoals(("6001", "Grow", null, []), ("6002", "Paint", "Art", []));
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Workspace.Server.Files.SilentKey = await db.RawItems.Where(item => item.Kind == RawItemKind.GoalMembers && item.Gid == "6002").Select(item => item.StorageKey).SingleAsync(Ct);
        await Crawl.Load.StartAsync(Bulk(), Ct);
        AsanaImportView running = await Crawl.UntilAsync(view => view.Load!.Goals.Done == 1, "The first goal was not counted.");
        Assert.Equal(2, running.Load!.Goals.Count);
        Assert.Equal(["Grow"], await db.Goals.Select(goal => goal.Name).ToListAsync(Ct));

        await Crawl.Load.StopAsync(Ct);

        Assert.Equal(ImportLoadState.Stopped, (await Crawl.Import.GetAsync(Ct)).Load!.State);
        Assert.Equal((0, 0), (await db.Goals.CountAsync(Ct), await db.Projects.CountAsync(Ct)));
    }

    [Fact]
    public async Task Connections_refused_to_the_latest_crawl_are_those_an_earlier_one_read()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", ["1001"]));
        await Crawl.CrawlAsync();
        Crawl.Asana.Errors["goal_relationships/6001"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        await LoadTrialAsync(await TrialAsync("Spring release"));

        Assert.Equal(1, (await Crawl.Import.GetAsync(Ct)).Load!.Added.Goals);
    }

    [Fact]
    public async Task A_goal_loaded_again_after_its_load_broke_off_arrives_once_and_is_reported_once()
    {
        Crawl.OfferGoals(("6001", "Paint", "Art", ["1001"]), ("6002", "Grow", null, ["6001"]));
        Crawl.DescribeGoal("6001", """{"start_on":null,"due_on":null}""");
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));

        await Crawl.RunAsync(await BreakOffAsync("Paint"));

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.True(await db.ImportLoadGoals.AllAsync(row => row.IsDone, Ct));
        Assert.Equal(["Grow", "Paint"], await db.Goals.OrderBy(goal => goal.Name).Select(goal => goal.Name).ToListAsync(Ct));
        Assert.Single(await db.ImportReportEntries.Where(entry => entry.SourceGid == "6001").ToListAsync(Ct));
    }

    [Fact]
    public async Task Someone_removed_from_the_owning_team_as_their_goal_arrives_does_not_own_it()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email)]);
        Crawl.OfferGoals(("6001", "Paint", "Art", ["1001"]));
        Crawl.DescribeGoal("6001", """{"owner":{"gid":"600","name":"Lina Haddad"}}""");
        await Crawl.CrawlAsync();
        await LoadTrialAsync(await TrialAsync("Spring release"));
        await RunAsLeadLeavesAsync(await BreakOffAsync("Paint"));

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Null((await db.Goals.SingleAsync(Ct)).OwnerId);
        Assert.Equal([("Paint", ImportReportKind.GoalOwnerDropped, "Lina Haddad")], await GoalEntriesAsync());
    }

    [Fact]
    public async Task A_load_that_fails_at_a_goal_removes_the_goals_and_projects_it_added()
    {
        Crawl.OfferGoals(("6001", "Grow", null, []), ("6002", "Paint", "Art", []));
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.AsanaGoals.Where(goal => goal.Gid == "6002").ExecuteUpdateAsync(set => set.SetProperty(goal => goal.Gid, "6999"), Ct);

        await Crawl.Load.StartAsync(Bulk(), Ct);
        AsanaImportView view = await Crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, view.Load!.State);
        Assert.Equal((0, 0, 0), (await db.Goals.CountAsync(Ct), await db.Projects.CountAsync(Ct), await db.ImportReportEntries.CountAsync(Ct)));
    }

    [Fact]
    public async Task The_Goal_team_rows_are_read_a_page_at_a_time_and_go_when_another_workspace_is_chosen()
    {
        Crawl.OfferGoals(Enumerable.Range(0, AsanaMappingQuery.PAGE_SIZE + 1).Select(number => ($"6{number:000}", $"Goal {number:000}", (string?)$"Team {number:000}", Array.Empty<string>())).ToArray());
        await Crawl.CrawlAsync();

        AsanaMappingView first = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE + 1), (first.GoalTeams.Count, first.GoalTeamCount));
        Assert.Equal("Team 050", (await Mapping.GetAsync(new AsanaMappingQuery { GoalTeamPages = 2 }, Ct)).GoalTeams[^1].Name);

        await Crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "200" }, Ct);
        Assert.Equal(0, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).GoalTeamCount);
    }

    private static GoalTeamChoice Choice(long row, long teamId) => new() { GoalTeamId = row, TeamId = teamId };

    private async Task<GoalTeamMappingRow> RowAsync(string name) => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).GoalTeams.Single(row => row.Name == name);

    private async Task<IReadOnlyList<(string Name, string? Team)>> TeamsOfRowsAsync() =>
        (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).GoalTeams.Select(row => (row.Name, row.TeamName)).OrderBy(row => row.Name, StringComparer.Ordinal).ToList();

    private async Task ChooseTeamAsync(string name, long teamId) => await Mapping.ChangeGoalTeamAsync(Choice((await RowAsync(name)).GoalTeamId, teamId), Ct);
}
